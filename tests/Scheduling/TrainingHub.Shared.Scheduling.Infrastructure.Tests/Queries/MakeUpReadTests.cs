using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// ENR-80, ENR-83, ENR-84, NOT-41 to NOT-44. A make-up read back from the database: the hours it takes,
/// who hears of the class, and what becomes of it when the classes or the enrollment around it change
/// (ADR 0200).
/// </summary>
public sealed class MakeUpReadTests : IAsyncLifetime
{
    private readonly Mock<ITrainerAccountQuery> _trainers = new();
    private readonly SqliteConnection _identityConnection = new("DataSource=:memory:");
    private readonly List<MakeUpChangedIntegrationEvent> _staged = [];
    private SchedulingStore _store = null!;
    private TrainingIdentityDbContext _identity = null!;
    private MakeUpScene _scene = null!;
    private UserId _guest = null!;
    private DateTimeOffset _now;

    /// <summary>Stores a missed class and the class of another session that may make up for it.</summary>
    public async Task InitializeAsync()
    {
        _store = await SchedulingStore.CreateAsync();
        await _identityConnection.OpenAsync();
        _identity = new TrainingIdentityDbContext(new DbContextOptionsBuilder<TrainingIdentityDbContext>().UseSqlite(_identityConnection).Options);
        await _identity.Database.EnsureCreatedAsync();
        var account = new IdentityUser<Guid>
        {
            Id = Guid.CreateVersion7(),
            UserName = "guest@example.org",
            Email = "guest@example.org",
            SecurityStamp = Guid.NewGuid().ToString()
        };
        _identity.Users.Add(account);
        await _identity.SaveChangesAsync();
        _guest = UserId.Create(account.Id);
        _scene = await PublishedSessions.MissedClassAsync(_store, _guest, laterHostClass: true);
        _now = _scene.Asked;
    }

    /// <summary>Closes both databases.</summary>
    public async Task DisposeAsync()
    {
        await _identity.DisposeAsync();
        await _identityConnection.DisposeAsync();
        await _store.DisposeAsync();
    }

    /// <summary>A make-up survives the round trip with and without a class, a seat and each of its dates.</summary>
    [Fact]
    public async Task AMakeUp_ComesBackFromTheDatabase_AtEveryStep()
    {
        var id = await RequestAsync();
        (await ReadAsync(id)).Should().BeEquivalentTo(new
        {
            Status = MakeUpStatus.Requested,
            Host = (HostClass?)null,
            ConfirmBy = (DateTimeOffset?)null,
            Seat = (DeliveryChoice?)null,
            BookedAt = (DateTimeOffset?)null,
            ReopenedAt = (DateTimeOffset?)null,
            EndedAt = (DateTimeOffset?)null,
            MissedStart = _scene.MissedSchedule.StartsAt,
            RequestedAt = _now
        });

        await ProposeAsync(id);
        var proposed = await ReadAsync(id);
        proposed.Should().BeEquivalentTo(new { Status = MakeUpStatus.Proposed, Seat = DeliveryChoice.Onsite, ConfirmBy = (DateTimeOffset?)_now.AddDays(3) });
        proposed.SpentProposals.Should().Be(SpentProposals.None);
        (await HostOccupancyAsync()).Should().Be(1);

        await ConfirmAsync(id);
        var booked = await ReadAsync(id);
        booked.Should().BeEquivalentTo(new { Status = MakeUpStatus.Booked, Seat = DeliveryChoice.Onsite, BookedAt = (DateTimeOffset?)_now });
        booked.Host!.TrainingSessionId.Value.Should().Be(_scene.Host);
        booked.Host.TrainingOccurrenceId.Value.Should().Be(_scene.HostClass);
        booked.Host.StartsAt.Should().Be(_scene.HostSchedule.StartsAt);

        (await ChangeAsync(change => change.CancelAsync(id, default))).ShouldBeSuccess();
        (await ReadAsync(id)).Should().BeEquivalentTo(new { Status = MakeUpStatus.Canceled, EndedAt = (DateTimeOffset?)_now });
        (await ReadAsync(id)).SpentProposals.Count.Should().Be(1, "a class given up is used");
    }

    /// <summary>The index of the database refuses a second open make-up of one absence.</summary>
    [Fact]
    public async Task ASecondOpenRequest_IsRefusedByTheDatabase()
    {
        await RequestAsync();
        await using var context = _store.OpenSession();
        var repository = new MakeUpRepository(context);
        var stored = (await repository.GetByAbsenceAsync(EnrollmentId.Create(_scene.Enrollment), TrainingOccurrenceId.Create(_scene.Missed))).Single();

        var copy = () => _store.ExecuteAsync($"""
            INSERT INTO "MakeUp" ("Id", "EnrollmentId", "TrainingId", "MissedSessionId", "MissedOccurrenceId", "MissedStart", "Status", "RequestedAt", "ProposalsSpent", "CreatedOn", "RowVersion")
            SELECT {Guid.NewGuid()}, "EnrollmentId", "TrainingId", "MissedSessionId", "MissedOccurrenceId", "MissedStart", 'Proposed', "RequestedAt", "ProposalsSpent", "CreatedOn", "RowVersion" FROM "MakeUp"
            """);

        await copy.Should().ThrowAsync<SqliteException>().WithMessage("*UNIQUE*");
        stored.Status.Should().Be(MakeUpStatus.Requested);
    }

    /// <summary>The class booked takes the participant's hours, shows on their calendar and gives a way in to it.</summary>
    [Fact]
    public async Task ABookedClass_IsACommitment_OnThatDateOnly()
    {
        var id = await RequestAsync();
        (await CommitmentsAsync()).Should().NotContain(_scene.HostSchedule);
        (await CalendarAsync()).Items.Should().NotContain(entry => entry.IsMakeUp);

        await BookAsync(id);

        (await CommitmentsAsync()).Should().Contain(_scene.HostSchedule);
        var entry = (await CalendarAsync()).Items.Should().ContainSingle(item => item.IsMakeUp).Subject;
        entry.Should().BeEquivalentTo(new { TrainingSessionId = _scene.Host, TrainingOccurrenceId = _scene.HostClass, StartsAt = (DateTimeOffset?)_scene.HostSchedule.StartsAt });
        await using var context = _store.OpenSession();
        (await new TrainingSessionRepository(context).GetAppointmentsAsync(_guest, null, exceptSession: null))
            .Should().ContainSingle(appointment => appointment.Schedule == _scene.HostSchedule).Which.Location.Should().NotBeNull();
        (await new EnrollmentRepository(context).HoldsASeatAsync(TrainingSessionId.Create(_scene.Host), _guest)).Should().BeFalse();
    }

    /// <summary>The guest is reminded once of the class, with its way in, and of no other of the host session.</summary>
    [Fact]
    public async Task ABookedClass_IsRemindedOfOnce()
    {
        await BookAsync(await RequestAsync());
        _now = _scene.HostSchedule.StartsAt.AddHours(-24);

        (await RemindAsync()).Should().Contain((_scene.Enrollment, _scene.HostClass));
        (await RemindAsync()).Should().BeEmpty();

        await using var context = _store.OpenSession();
        var reminder = await new OccurrenceReminderQuery(context).GetByEnrollmentIdAsync(_scene.Enrollment, _scene.HostClass);
        reminder.Should().BeEquivalentTo(new { _scene.HostSchedule.StartsAt, OccurrenceNumber = 1, OccurrenceCount = 1, Seat = "Onsite" });
        reminder!.Access!.Street.Should().NotBeNull();
        (await new OccurrenceReminderQuery(context).GetByEnrollmentIdAsync(_scene.Enrollment, Guid.NewGuid())).Should().BeNull();
    }

    /// <summary>The guest hears that their class moved to another room, or lost its date.</summary>
    [Fact]
    public async Task AChangeOfPlace_ReachesTheGuest()
    {
        await BookAsync(await RequestAsync());
        await ChangeHostAsync((session, calendar) => TrainingSessionPlanningDomainService.ChangeVenue(session, calendar,
            TrainingOccurrenceId.Create(_scene.HostClass), Deliveries.Elsewhere(), Deliveries.BurstPipe(), UserId.Generate(), _now));

        (await AskAsync(query => query.GetForVenueChangeAsync(_scene.Host, _scene.HostClass, _now)))!
            .Participants.Should().ContainSingle().Which.EmailAddress.Should().Be("guest@example.org");
        (await AskAsync(query => query.GetRemoteByTrainingSessionIdAsync(_scene.Host))).Should().BeEmpty("their seat is in the room");
    }

    /// <summary>The remote room reaches a guest who opens it.</summary>
    [Fact]
    public async Task TheRemoteRoom_ReachesARemoteGuest()
    {
        await BookAsync(await RequestAsync(), "Remote");

        (await AskAsync(query => query.GetRemoteByTrainingSessionIdAsync(_scene.Host))).Should().ContainSingle();
        _now = _scene.HostSchedule.EndsAt;
        (await AskAsync(query => query.GetRemoteByTrainingSessionIdAsync(_scene.Host))).Should().BeEmpty();
    }

    /// <summary>
    /// A canceled class, confirmed or only proposed, sends the request back to the trainer in the same save, and
    /// tells both. It uses none of the three proposals.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task ACanceledHost_ReopensTheRequest(bool wholeSession, bool confirmed)
    {
        var id = await RequestAsync();
        await (confirmed ? BookAsync(id) : ProposeAsync(id));
        _staged.Clear();

        await ChangeHostAsync((session, calendar) => wholeSession
            ? TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(_now))
            : TrainingSessionPlanningDomainService.CancelOccurrence(
                session, calendar, TrainingOccurrenceId.Create(_scene.HostClass), Cancellations.ByTheTrainer(_now), []));

        (await ReadAsync(id)).Should().BeEquivalentTo(new { Status = MakeUpStatus.Requested, Seat = (DeliveryChoice?)null, ReopenedAt = (DateTimeOffset?)_now, SpentProposals = SpentProposals.None });
        _staged.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { MakeUpId = id, Step = "Reopened", ParticipantId = _guest.Value, HostStart = (DateTimeOffset?)_scene.HostSchedule.StartsAt });
        (await CommitmentsAsync()).Should().NotContain(_scene.HostSchedule);
    }

    /// <summary>A class its trainer finally did not give counts for nobody, and the request opens again.</summary>
    [Fact]
    public async Task AHostClassNotGiven_ReopensTheRequest()
    {
        var id = await RequestAsync();
        await BookAsync(id);
        _now = _scene.HostSchedule.EndsAt;
        await using (var context = Recording())
        {
            var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(_scene.Host)))!;
            var hosted = await new MakeUpRepository(context).GetByHostSessionAsync(session.Id);
            var sheets = new AttendanceSheetRepository(context);
            var sheet = AttendanceSheet.Open(session, TrainingOccurrenceId.Create(_scene.HostClass), [], _now, hosted).ShouldBeSuccess();
            sheet.Entries.Should().ContainSingle(entry => entry.IsGuest);
            sheets.Add(sheet);
            sheet.DeclareNotGiven(NotGivenCause.TrainerUnavailable, null, _now).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadAsync(id)).Should().BeEquivalentTo(new { Status = MakeUpStatus.Requested, ReopenedAt = (DateTimeOffset?)_now });
        await using var read = _store.OpenSession();
        (await new AttendanceSheetRepository(read).GetByOccurrenceAsync(TrainingOccurrenceId.Create(_scene.HostClass)))!
            .Entries.Should().ContainSingle(entry => entry.IsGuest, "the stored line still says who came as a guest");
    }

    /// <summary>Administration finds the mark taken on the host sheet beside the participant's own (ADM-07).</summary>
    [Fact]
    public async Task AGuestsMark_IsFoundByAdministration()
    {
        await BookAsync(await RequestAsync());
        _now = _scene.HostSchedule.EndsAt;
        await using (var context = Recording())
        {
            var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(_scene.Host)))!;
            var hosted = await new MakeUpRepository(context).GetByHostSessionAsync(session.Id);
            var sheet = AttendanceSheet.Open(session, TrainingOccurrenceId.Create(_scene.HostClass), [], _now, hosted).ShouldBeSuccess();
            sheet.RecordMark(EnrollmentId.Create(_scene.Enrollment), AttendanceMark.Present, UserId.Generate(), _now).ShouldBeSuccess();
            new AttendanceSheetRepository(context).Add(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        List<(Guid Occurrence, AttendanceMark Mark)> marks = [];
        await foreach (var recorded in read.GetRecordedAsync([_guest], CancellationToken.None))
        {
            marks.Add((recorded.TrainingOccurrenceId.Value, recorded.Mark));
        }

        marks.Should().Equal((_scene.HostClass, AttendanceMark.Present), (_scene.Missed, AttendanceMark.Absent));
    }

    /// <summary>A moved class keeps the place and asks the participant again.</summary>
    [Fact]
    public async Task AMovedHost_AsksForAFreshConfirmation()
    {
        var id = await RequestAsync();
        await BookAsync(id);
        _staged.Clear();
        var moved = OccurrenceSchedule.Create(_scene.HostSchedule.StartsAt.AddDays(7), _scene.HostSchedule.EndsAt.AddDays(7)).ShouldBeSuccess();

        await ChangeHostAsync((session, calendar) => TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar,
            TrainingOccurrenceId.Create(_scene.HostClass), moved, RescheduleReason.Planned, UserId.Generate(), _now));

        (await ReadAsync(id)).Should().BeEquivalentTo(new { Status = MakeUpStatus.Proposed, ConfirmBy = (DateTimeOffset?)_now.AddDays(3), MovedAt = (DateTimeOffset?)_now, Seat = DeliveryChoice.Onsite });
        _staged.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Step = "Moved", HostStart = (DateTimeOffset?)moved.StartsAt, Seat = "Onsite" });
        (await HostOccupancyAsync()).Should().Be(1, "the place waits for the answer to the new date");
    }

    /// <summary>
    /// A proposal made before places were held has none at the new date either. The notice promises nothing: the
    /// request goes back to the trainer, whose next proposal holds a place (ADR 0211).
    /// </summary>
    [Fact]
    public async Task AMovedHost_WithoutAPlaceHeld_ReopensTheRequest()
    {
        var id = await RequestAsync();
        await ProposeAsync(id);
        await _store.ExecuteAsync($"UPDATE [MakeUp] SET [Seat] = NULL");
        await _store.ExecuteAsync($"UPDATE [TrainingOccurrence] SET [OnsiteSeatsTaken] = 0, [OnsiteGuestSeats] = 0 WHERE [OnsiteGuestSeats] = 1");
        _staged.Clear();
        var moved = OccurrenceSchedule.Create(_scene.HostSchedule.StartsAt.AddDays(7), _scene.HostSchedule.EndsAt.AddDays(7)).ShouldBeSuccess();

        await ChangeHostAsync((session, calendar) => TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar,
            TrainingOccurrenceId.Create(_scene.HostClass), moved, RescheduleReason.Planned, UserId.Generate(), _now));

        (await ReadAsync(id)).Should().BeEquivalentTo(new { Status = MakeUpStatus.Requested, Seat = (DeliveryChoice?)null, SpentProposals = SpentProposals.None });
        _staged.Should().ContainSingle().Which.Step.Should().Be("Reopened");
        (await HostOccupancyAsync()).Should().Be(0);
    }

    /// <summary>
    /// ADR 0211. A proposal made before places were held did not keep its session from being discarded. Whatever reaches it
    /// next still ends it: confirming says that the request changed, and nothing else needs the session.
    /// </summary>
    [Theory]
    [InlineData("Confirm", 0, "Proposed")]
    [InlineData("Cancel", 0, "Canceled")]
    [InlineData("Cancel", 3, "Canceled")]
    [InlineData("Refuse", 3, "Refused")]
    [InlineData("ProposeElsewhere", 3, "Proposed")]
    [InlineData("Leave", 0, "Closed")]
    [InlineData("Erase", 0, "Closed")]
    [InlineData("Erase", 3, "Closed")]
    public async Task AnOldProposal_WhoseSessionIsGone_StopsNothing(string next, int daysLater, string status)
    {
        var id = await RequestAsync();
        await ProposeAsync(id);
        await PublishedSessions.DiscardTheHostOfAnOldProposalAsync(_store, _scene);
        _now = _now.AddDays(daysLater);
        (await ReadOwnAsync()).Should().BeEquivalentTo(
            new { Status = daysLater == 0 ? "Proposed" : "Requested", ProposalsLeft = 3, CanCancel = true });
        switch (next)
        {
            case "Confirm":
                (await ChangeAsync(change => change.ConfirmAsync(
                    id, new MakeUpConfirmationRequest(_scene.HostSchedule.StartsAt, "Onsite", null), default))).ShouldContainError(MakeUpErrorCodes.Changed);
                break;
            case "Cancel":
                (await ChangeAsync(change => change.CancelAsync(id, default))).ShouldBeSuccess();
                break;
            case "Refuse":
                _scene = await PublishedSessions.AnotherHostAsync(_store, _scene);
                (await ChangeAsync(change => change.RefuseAsync(id, default))).ShouldBeSuccess();
                break;
            case "ProposeElsewhere":
                _scene = await PublishedSessions.AnotherHostAsync(_store, _scene);
                await ProposeAsync(id);
                (await HostOccupancyAsync()).Should().Be(1);
                break;
            case "Leave":
                await LeaveAsync();
                break;
            default:
                await EraseAsync();
                break;
        }

        var makeUp = await ReadAsync(id);
        makeUp.Status.Name.Should().Be(status);
        makeUp.SpentProposals.Should().Be(SpentProposals.None);
    }

    /// <summary>ENR-103. The proposals found for an enrollment are those of its own participant, in that session alone.</summary>
    [Fact]
    public async Task AProposal_IsFoundForItsParticipant_InItsSessionAlone()
    {
        var id = await RequestAsync();
        await ProposeAsync(id);
        var elsewhere = await PublishedSessions.AnotherHostAsync(_store, _scene);
        await using var context = _store.OpenSession();
        var makeUps = new MakeUpRepository(context);

        (await makeUps.GetProposedToAsync(_guest, TrainingSessionId.Create(_scene.Host))).Should().ContainSingle().Which.Id.Value.Should().Be(id);
        (await makeUps.GetProposedToAsync(_guest, TrainingSessionId.Create(elsewhere.Host))).Should().BeEmpty();
        (await makeUps.GetProposedToAsync(UserId.Generate(), TrainingSessionId.Create(_scene.Host))).Should().BeEmpty();
    }

    /// <summary>
    /// ENR-100. A participant has a make-up place in a class while a proposal of it awaits their answer and once they
    /// confirmed it, and in no other class.
    /// </summary>
    [Theory]
    [InlineData("Requested", 0, false)]
    [InlineData("Proposed", 0, true)]
    [InlineData("Proposed", -1, true)]
    [InlineData("Lapsed", 0, false)]
    [InlineData("Booked", 0, true)]
    [InlineData("GivenUp", 0, false)]
    public async Task AMakeUpPlace_IsHeldFromTheProposalOn(string step, int ticks, bool held)
    {
        var id = await RequestAsync();
        if (step != "Requested")
        {
            await (step is "Booked" or "GivenUp" ? BookAsync(id) : ProposeAsync(id));
        }

        if (step == "GivenUp")
        {
            (await ChangeAsync(change => change.CancelAsync(id, default))).ShouldBeSuccess();
        }

        var now = step == "Lapsed" || ticks != 0 ? _now.Add(MakeUp.ConfirmationDelay).AddTicks(ticks) : _now;
        await using var context = _store.OpenSession();
        var enrollments = new EnrollmentRepository(context);
        var later = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(_scene.Host)))!
            .Occurrences.MaxBy(day => day.Schedule.StartsAt)!.Id;

        (await enrollments.HoldsAMakeUpPlaceAsync(TrainingOccurrenceId.Create(_scene.HostClass), _guest, now)).Should().Be(held);
        (await enrollments.HoldsAMakeUpPlaceAsync(TrainingOccurrenceId.Create(_scene.HostClass), UserId.Generate(), now)).Should().BeFalse();
        (await enrollments.HoldsAMakeUpPlaceAsync(later, _guest, now)).Should().BeFalse();
    }

    /// <summary>A mark corrected, or an enrollment that ended, closes what was open and frees the place without a notice.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task WithoutTheAbsenceOrTheEnrollment_TheMakeUpCloses(bool markCorrected, bool booked)
    {
        var id = await RequestAsync();
        if (booked)
        {
            await BookAsync(id);
        }

        _staged.Clear();
        await using (var context = Recording())
        {
            if (markCorrected)
            {
                var sheet = (await new AttendanceSheetRepository(context).GetByOccurrenceAsync(TrainingOccurrenceId.Create(_scene.Missed)))!;
                sheet.RecordMark(EnrollmentId.Create(_scene.Enrollment), AttendanceMark.Late, UserId.Generate(), _now).ShouldBeSuccess();
            }
            else
            {
                await LeaveAsync(context);
            }

            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadAsync(id)).Status.Should().Be(MakeUpStatus.Closed);
        (await HostOccupancyAsync()).Should().Be(0);
        _staged.Should().BeEmpty();
    }

    /// <summary>Erasing the account closes the make-up, and a repeated delivery changes nothing.</summary>
    [Fact]
    public async Task AnErasedAccount_LeavesNoPlaceBehind()
    {
        var id = await RequestAsync();
        await BookAsync(id);

        for (var delivery = 0; delivery < 2; delivery++)
        {
            await EraseAsync();
        }

        (await ReadAsync(id)).Status.Should().Be(MakeUpStatus.Closed);
        (await HostOccupancyAsync()).Should().Be(0);
    }

    /// <summary>Every step names the trainer who answers, the participant's account and the seat held by then.</summary>
    [Fact]
    public async Task EveryStep_IsStagedForTheTrainerWhoAnswers()
    {
        var id = await RequestAsync();
        await BookAsync(id);

        _staged.Select(fact => fact.Step).Should().Equal("Requested", "Proposed", "Booked");
        _staged.Should().OnlyContain(fact => fact.MakeUpId == id && fact.EnrollmentId == _scene.Enrollment && fact.TrainingId == _scene.Training
            && fact.ParticipantId == _guest.Value && fact.MissedStart == _scene.MissedSchedule.StartsAt);
        _staged[1].TrainerId.Should().Be(_scene.HostTrainer.Value);
        _staged[1].ConfirmBy.Should().Be(_now.AddDays(3));
        _staged[2].ConfirmBy.Should().BeNull();
        _staged.Select(fact => fact.Seat).Should().Equal(null, "Onsite", "Onsite");
    }

    private async Task EraseAsync()
    {
        await using var context = _store.OpenSession();
        await new WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler(new EnrollmentRepository(context),
            new TrainingSessionRepository(context), new MakeUpRepository(context), new SchedulingUnitOfWork(context), new ManualClock(_now))
            .HandleAsync(new AccountErasedIntegrationEvent(_guest.Value, "guest@example.org", "guest@example.org", null), CancellationToken.None);
    }

    private async Task LeaveAsync()
    {
        await using var context = Recording();
        await LeaveAsync(context);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task LeaveAsync(Infrastructure.ThirdParty.EfCore.SchedulingDbContext context)
    {
        var enrollment = (await new EnrollmentRepository(context).GetByIdAsync(EnrollmentId.Create(_scene.Enrollment)))!;
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(_scene.Session)))!;
        EnrollmentDomainService.Leave(session, enrollment, _now).ShouldBeSuccess();
    }

    private async Task<MakeUpDto> ReadOwnAsync()
    {
        await using var context = _store.OpenSession();

        return (await new MakeUpQuery(context, Mock.Of<ITrainingTitleQuery>(), Mock.Of<IAccountNameStore>(), new ManualClock(_now))
            .GetByEnrollmentAsync(_scene.Enrollment, _now, CancellationToken.None)).Single();
    }

    private async Task<Guid> RequestAsync()
    {
        var id = Guid.NewGuid();
        (await ChangeAsync(change => change.RequestAsync(
            MakeUpId.Create(id), new MakeUpRequest(_scene.Enrollment, _scene.Missed, null), CancellationToken.None))).ShouldBeSuccess();

        return id;
    }

    private async Task BookAsync(Guid id, string seat = "Onsite")
    {
        await ProposeAsync(id);
        await ConfirmAsync(id, seat);
    }

    private async Task ProposeAsync(Guid id) => (await ChangeAsync(change => change.ProposeAsync(
        id, new MakeUpClassRequest(_scene.Host, _scene.HostClass), default))).ShouldBeSuccess();

    private async Task ConfirmAsync(Guid id, string seat = "Onsite")
    {
        (await ChangeAsync(change => change.ConfirmAsync(
            id, new MakeUpConfirmationRequest(_scene.HostSchedule.StartsAt, seat, null), default))).ShouldBeSuccess();
    }

    private async Task<Result> ChangeAsync(Func<MakeUpChange, Task<Result>> step)
    {
        var caller = new Mock<ICurrentUserService>();
        caller.SetupGet(user => user.UserId).Returns(_guest.Value);
        caller.SetupGet(user => user.TrainerId).Returns(_scene.HostTrainer.Value);
        await using var context = Recording();

        return await step(new MakeUpChange(new MakeUpRepository(context), new EnrollmentRepository(context), new TrainingSessionRepository(context),
            new AttendanceSheetRepository(context), caller.Object, new SchedulingUnitOfWork(context), new ManualClock(_now)));
    }

    private async Task ChangeHostAsync(Func<TrainingSession, TrainerCalendar, Result> change)
    {
        await using var context = Recording();
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(_scene.Host)))!;
        var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(_scene.HostTrainer))!;
        change(session, calendar).ShouldBeSuccess();
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private Infrastructure.ThirdParty.EfCore.SchedulingDbContext Recording()
    {
        var dispatcher = new MakeUpDispatcher(_staged, new ManualClock(_now));

        return dispatcher.Context = _store.OpenSession(new DomainEventInterceptor(dispatcher));
    }

    private async Task<MakeUp> ReadAsync(Guid id)
    {
        await using var context = _store.OpenSession();

        return (await new MakeUpRepository(context).GetByIdAsync(MakeUpId.Create(id)))!;
    }

    private async Task<int> HostOccupancyAsync()
    {
        await using var context = _store.OpenSession();

        return (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(_scene.Host)))!
            .Occurrences.Sum(day => day.Occupancy.Total);
    }

    private async Task<IReadOnlyList<OccurrenceSchedule>> CommitmentsAsync()
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetCommitmentsAsync(_guest, null, TrainingSessionId.Generate());
    }

    private async Task<PagedResult<Application.Dtos.PersonalCalendars.PersonalCalendarEntryDto>> CalendarAsync()
    {
        await using var context = _store.OpenSession();
        var caller = new Mock<ICurrentUserService>();
        caller.SetupGet(user => user.UserId).Returns(_guest.Value);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());

        return await new PersonalCalendarQuery(context, titles.Object, new ManualClock(_now)).GetAsync(caller.Object, new PageRequest(), default);
    }

    private async Task<List<(Guid Enrollment, Guid Occurrence)>> RemindAsync()
    {
        var reminded = new List<(Guid, Guid)>();
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        publisher.Setup(target => target.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) =>
            {
                var due = (TrainingOccurrenceReminderDueIntegrationEvent)fact;
                reminded.Add((due.EnrollmentId, due.TrainingOccurrenceId));
            }).Returns(Task.CompletedTask);
        await using var context = _store.OpenSession();
        await new OccurrenceReminders(new OccurrenceReminderLedger(context), publisher.Object, new SchedulingUnitOfWork(context),
            new ManualClock(_now)).StageDueAsync(TimeSpan.FromHours(24), 10);

        return reminded;
    }

    private async Task<T> AskAsync<T>(Func<IParticipantAccountQuery, Task<T>> ask)
    {
        await using var context = _store.OpenSession();

        return await ask(new ParticipantAccountQuery(context, _identity, _trainers.Object, new ManualClock(_now)));
    }

    /// <summary>The reactions of a make-up, dispatched inside the save as the hosts dispatch them.</summary>
    private sealed class MakeUpDispatcher(List<MakeUpChangedIntegrationEvent> staged, TimeProvider clock) : IDomainEventDispatcher
    {
        public Infrastructure.ThirdParty.EfCore.SchedulingDbContext Context { get; set; } = null!;

        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            var makeUps = new MakeUpRepository(Context);
            var sessions = new TrainingSessionRepository(Context);
            var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
            publisher.Setup(target => target.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
                .Callback<IntegrationEvent, CancellationToken>((fact, _) => staged.Add((MakeUpChangedIntegrationEvent)fact)).Returns(Task.CompletedTask);

            foreach (var domainEvent in domainEvents)
            {
                await (domainEvent switch
                {
                    MakeUpChangedDomainEvent changed => new PublishIntegrationEventWhenMakeUpChangedDomainEventHandler(
                        publisher.Object, new EnrollmentRepository(Context), sessions).Handle(changed, cancellationToken),
                    AbsenceCorrectedDomainEvent corrected =>
                        new CloseMakeUpsWhenAbsenceCorrectedDomainEventHandler(makeUps, sessions, clock).Handle(corrected, cancellationToken),
                    EnrollmentEndedDomainEvent ended =>
                        new CloseMakeUpsWhenEnrollmentEndedDomainEventHandler(makeUps, sessions, clock).Handle(ended, cancellationToken),
                    OccurrenceNotGivenDomainEvent notGiven =>
                        new ReopenMakeUpsWhenOccurrenceNotGivenDomainEventHandler(makeUps, sessions, clock).Handle(notGiven, cancellationToken),
                    TrainingSessionCanceledDomainEvent canceled =>
                        new ReopenMakeUpsWhenTrainingSessionCanceledDomainEventHandler(makeUps, sessions).Handle(canceled, cancellationToken),
                    TrainingOccurrenceCanceledDomainEvent canceled =>
                        new ReopenMakeUpsWhenTrainingOccurrenceCanceledDomainEventHandler(makeUps, sessions, clock).Handle(canceled, cancellationToken),
                    TrainingOccurrenceRescheduledDomainEvent moved =>
                        new MoveMakeUpsWhenTrainingOccurrenceRescheduledDomainEventHandler(makeUps, sessions, clock).Handle(moved, cancellationToken),
                    _ => ValueTask.CompletedTask
                });
            }
        }
    }
}
