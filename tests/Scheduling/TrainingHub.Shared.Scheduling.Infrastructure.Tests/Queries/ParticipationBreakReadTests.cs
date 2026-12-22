using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// ENR-70, NOT-40. A break read back from the database keeps the commitment and the notices about the
/// dates, and takes away the reminder and the way in, until the participant returns (ADR 0199).
/// </summary>
public sealed class ParticipationBreakReadTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Later = Moments.Now.AddHours(1);

    private readonly Mock<ITrainerAccountQuery> _trainers = new();
    private readonly SqliteConnection _identityConnection = new("DataSource=:memory:");
    private DateTimeOffset _now = Later;
    private SchedulingStore _store = null!;
    private TrainingIdentityDbContext _identity = null!;
    private TrainingSession _session = null!;
    private Enrollment _paused = null!;
    private Enrollment _attending = null!;
    private TrainingOccurrence[] _days = null!;

    /// <summary>Stores a weekly session: one participant misses the second and third classes, the other none.</summary>
    public async Task InitializeAsync()
    {
        _store = await SchedulingStore.CreateAsync();
        await _identityConnection.OpenAsync();
        _identity = new TrainingIdentityDbContext(new DbContextOptionsBuilder<TrainingIdentityDbContext>()
            .UseSqlite(_identityConnection).Options);
        await _identity.Database.EnsureCreatedAsync();

        (_session, var calendar) = Sessions.PublishedWeekly();
        _paused = PublishedSessions.Enroll(_session, await AnAccountAsync("paused@example.org"));
        _attending = PublishedSessions.Enroll(_session, await AnAccountAsync("attending@example.org"));
        _days = [.. _session.Occurrences.OrderBy(day => day.Schedule.StartsAt)];
        EnrollmentDomainService.ChangeSeat(_session, _paused, _days[1].Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        TakeABreak(_paused, 3, 1, 2);

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(_session);
        new EnrollmentRepository(context).Add(_paused);
        new EnrollmentRepository(context).Add(_attending);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>Closes both databases.</summary>
    public async Task DisposeAsync()
    {
        await _identity.DisposeAsync();
        await _identityConnection.DisposeAsync();
        await _store.DisposeAsync();
    }

    /// <summary>A break survives the round trip whatever its state, and so does its absence.</summary>
    [Fact]
    public async Task ABreak_ComesBackFromTheDatabase_InEveryState()
    {
        (await ReadAsync(_attending)).ParticipationBreaks.Should().BeEmpty();
        (await ReadAsync(_paused)).ParticipationBreaks.Should().Equal(_paused.ParticipationBreaks);

        await ReturnAsync(_days[1].Schedule.StartsAt);
        await ChangeAsync((session, _, enrollment) => EnrollmentDomainService.RequestBreak(
            session, enrollment, [Shown(3)], Shown(4), _days[2].Schedule.StartsAt));

        var stored = (await ReadAsync(_paused)).ParticipationBreaks.ToArray();
        stored.Should().HaveCount(2);
        stored[0].RestoredOccurrences.Should().Equal(_days[2].Id);
        stored[0].Covers(_days[1].Id).Should().BeTrue();
        stored[1].IsPending.Should().BeTrue();
    }

    /// <summary>A stored break the domain refuses fails the read and names its column.</summary>
    [Fact]
    public async Task AStoredBreakTheDomainRefuses_FailsTheRead_NamingTheColumn()
    {
        const string empty = """[{"Occurrences":[],"ReturnOccurrence":{"TrainingOccurrenceId":"7c9e6679-7425-40de-944b-e07fc1f90ae7","StartsAt":"2027-04-07T08:00:00+00:00"},"RequestedAt":"2027-03-01T08:00:00+00:00","Decision":null,"EndedAt":null,"RestoredOccurrences":[]}]""";
        await _store.ExecuteAsync($"""UPDATE "Enrollment" SET "ParticipationBreaks" = {empty}""");

        var read = () => ReadAsync(_paused);

        (await read.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("The stored ParticipationBreaks is one the domain refuses*");
    }

    /// <summary>
    /// The seat is kept, so its hours stay taken and a change of date is still announced. A change of
    /// place only says how to get in, and waits for whoever attends.
    /// </summary>
    [Fact]
    public async Task TheMissedClass_StaysACommitment_AndItsDatesAreStillAnnounced()
    {
        await using (var context = _store.OpenSession())
        {
            (await new TrainingSessionRepository(context).GetCommitmentsAsync(_paused.Participant, null, TrainingSessionId.Generate()))
                .Should().HaveCount(5);
        }

        (await AskAsync(query => query.GetForRescheduleAsync(_session.Id.Value, _days[1].Id.Value))).Should().HaveCount(2);

        await ChangeAsync((session, calendar, _) => TrainingSessionPlanningDomainService.ChangeVenue(
            session, calendar, _days[2].Id, Deliveries.Elsewhere(), Deliveries.BurstPipe(), UserId.Generate(), Later));
        (await AskAsync(query => query.GetForVenueChangeAsync(_session.Id.Value, _days[2].Id.Value, Later)))!
            .Participants.Should().ContainSingle().Which.EmailAddress.Should().Be("attending@example.org");
    }

    /// <summary>The remote room reaches whoever is expected in it, and them again once they return.</summary>
    [Fact]
    public async Task TheRemoteRoom_IsForWhoeverIsExpectedInIt()
    {
        (await AskAsync(query => query.GetRemoteByTrainingSessionIdAsync(_session.Id.Value))).Should().BeEmpty();
        (await AccessAsync())!.RemoteUrl.Should().BeNull("the one remote class is missed");

        await ReturnAsync(Later);

        (await AskAsync(query => query.GetRemoteByTrainingSessionIdAsync(_session.Id.Value))).Should().ContainSingle();
        (await AccessAsync())!.RemoteUrl.Should().NotBeNull();
    }

    /// <summary>
    /// The participant on break is owed no reminder and leaves no line behind, whatever the size of the
    /// batch, so returning inside the last day is still reminded of.
    /// </summary>
    [Fact]
    public async Task AReminder_SkipsTheBreakWithoutSettlingIt_AndFollowsAnEarlyReturn()
    {
        _now = _days[1].Schedule.StartsAt.AddHours(-24);

        (await RemindAsync(1)).Should().Equal(_attending.Id.Value);
        (await RemindAsync(1)).Should().BeEmpty();
        await using (var context = _store.OpenSession())
        {
            (await context.OccurrenceReminders.CountAsync()).Should().Be(1, "a break settles nothing");
        }

        (await ReminderAsync(_days[1])).Should().BeNull("a reminder staged before the approval is not written");
        await ReturnAsync(_now);

        (await RemindAsync(1)).Should().Equal(_paused.Id.Value);
        (await ReminderAsync(_days[1]))!.OccurrenceNumber.Should().Be(2);
    }

    /// <summary>A reminder counts the classes the participant attends.</summary>
    [Fact]
    public async Task AReminder_CountsTheClassesAttended()
        => (await ReminderAsync(_days[3])).Should().BeEquivalentTo(new { OccurrenceNumber = 2, OccurrenceCount = 3 });

    /// <summary>The calendar keeps the appointment and says it is missed.</summary>
    [Fact]
    public async Task TheCalendar_MarksTheClassesMissed()
    {
        await using var context = _store.OpenSession();
        var caller = new Mock<ICurrentUserService>();
        caller.SetupGet(user => user.UserId).Returns(_paused.Participant.Value);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());

        var page = await new PersonalCalendarQuery(context, titles.Object, new ManualClock(_now))
            .GetAsync(caller.Object, new PageRequest(), CancellationToken.None);

        page.Items.Select(entry => entry.OnBreak).Should().Equal(false, true, true, false, false);
    }

    /// <summary>
    /// Whoever will miss the first class is not asked to confirm it. A break can only reach it when the
    /// former first class moves after it.
    /// </summary>
    [Fact]
    public async Task TheReconfirmation_IsNotAskedOfWhoeverMissesTheFirstClass()
    {
        await ChangeAsync((session, calendar, _) => TrainingSessionPlanningDomainService.RescheduleOccurrence(
            session, calendar, _days[0].Id, Moments.ScheduleIn(70), RescheduleReason.Planned, UserId.Generate(), Later));
        _now = _days[1].Schedule.StartsAt.AddDays(-1);
        Guid revision;
        await using (var context = _store.OpenSession())
        {
            var due = await new ReconfirmationQuery(context).GetDueAsync(_now, 10, CancellationToken.None);
            foreach (var (enrollment, session) in due)
            {
                enrollment.InviteToReconfirm(session.FirstScheduleId).ShouldBeSuccess();
            }

            revision = due[0].Session.FirstScheduleId.Value;
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        var query = new ReconfirmationQuery(read);
        (await query.FindAsync(_attending.Id.Value, revision, _now, CancellationToken.None)).Should().NotBeNull();
        (await query.FindAsync(_paused.Id.Value, revision, _now, CancellationToken.None)).Should().BeNull();
    }

    private void TakeABreak(Enrollment enrollment, int back, params int[] missed)
    {
        EnrollmentDomainService.RequestBreak(_session, enrollment, [.. missed.Select(Shown)], Shown(back), Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.DecideBreak(_session, enrollment, _session.TrainerId, Moments.Now, true, Moments.Now).ShouldBeSuccess();
    }

    private BreakOccurrence Shown(int day) => BreakOccurrence.Create(_days[day].Id, _days[day].Schedule.StartsAt).ShouldBeSuccess();

    private Task ReturnAsync(DateTimeOffset now)
        => ChangeAsync((session, _, enrollment) => EnrollmentDomainService.ReturnFromBreak(session, enrollment, now));

    private async Task ChangeAsync(Func<TrainingSession, TrainerCalendar, Enrollment, Result> change)
    {
        await using var context = _store.OpenSession();
        var session = (await new TrainingSessionRepository(context).GetByIdAsync(_session.Id))!;
        var enrollment = (await new EnrollmentRepository(context).GetByIdAsync(_paused.Id))!;
        var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(_session.TrainerId))!;
        change(session, calendar, enrollment).ShouldBeSuccess();
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<Enrollment> ReadAsync(Enrollment enrollment)
    {
        await using var context = _store.OpenSession();
        return (await new EnrollmentRepository(context).GetByIdAsync(enrollment.Id))!;
    }

    private async Task<SessionAccessDto?> AccessAsync()
    {
        await using var context = _store.OpenSession();
        return await new EnrollmentAccessQuery(context, new ManualClock(_now)).GetByEnrollmentIdAsync(_paused.Id.Value);
    }

    private async Task<OccurrenceReminderDto?> ReminderAsync(TrainingOccurrence day)
    {
        await using var context = _store.OpenSession();
        return await new OccurrenceReminderQuery(context).GetByEnrollmentIdAsync(_paused.Id.Value, day.Id.Value);
    }

    private async Task<List<Guid>> RemindAsync(int batchSize)
    {
        var reminded = new List<Guid>();
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        publisher.Setup(target => target.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) =>
                reminded.Add(((TrainingOccurrenceReminderDueIntegrationEvent)fact).EnrollmentId)).Returns(Task.CompletedTask);
        await using var context = _store.OpenSession();
        await new OccurrenceReminders(new OccurrenceReminderLedger(context), publisher.Object, new SchedulingUnitOfWork(context),
            new ManualClock(_now)).StageDueAsync(TimeSpan.FromHours(24), batchSize);
        return reminded;
    }

    private async Task<T> AskAsync<T>(Func<IParticipantAccountQuery, Task<T>> ask)
    {
        await using var context = _store.OpenSession();
        return await ask(new ParticipantAccountQuery(context, _identity, _trainers.Object, new ManualClock(_now)));
    }

    private async Task<UserId> AnAccountAsync(string email)
    {
        var account = new IdentityUser<Guid>
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            SecurityStamp = Guid.NewGuid().ToString()
        };
        _identity.Users.Add(account);
        await _identity.SaveChangesAsync();
        return UserId.Create(account.Id);
    }
}
