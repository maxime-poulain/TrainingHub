using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// Who a session's notices reach: the accounts holding a seat, or holding one when the session was
/// canceled, each with the address, the name and the language a notice needs (ADR 0091, ADR 0132,
/// ADR 0135).
/// </summary>
/// <remarks>
/// Against two SQLite stores through the real models, as a host would read them: Scheduling's for
/// who holds a seat, the Identity store for the rest. Each row the port must leave out is written
/// beside one it must keep, so a filter that went missing fails here rather than in somebody's
/// inbox.
/// </remarks>
public sealed class ParticipantAccountQueryTests : IAsyncLifetime
{
    private readonly Mock<ITrainerAccountQuery> _trainers = new();
    private readonly Mock<TimeProvider> _clock = new();
    private readonly SqliteConnection _identityConnection = new("DataSource=:memory:");
    private SchedulingStore _store = null!;
    private TrainingIdentityDbContext _identity = null!;

    /// <summary>Builds both databases this test runs against.</summary>
    public async Task InitializeAsync()
    {
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _trainers.Setup(query => query.FindAccountIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, Guid>());
        _store = await SchedulingStore.CreateAsync();

        await _identityConnection.OpenAsync();
        _identity = new TrainingIdentityDbContext(new DbContextOptionsBuilder<TrainingIdentityDbContext>()
            .UseSqlite(_identityConnection)
            .Options);
        await _identity.Database.EnsureCreatedAsync();
    }

    /// <summary>Closes both connections, and the databases with them.</summary>
    public async Task DisposeAsync()
    {
        await _identity.DisposeAsync();
        await _identityConnection.DisposeAsync();
        await _store.DisposeAsync();
    }

    /// <summary>A private travel warning follows the effective seat and includes a participant teaching earlier.</summary>
    [Fact]
    public async Task Reschedule_WarnsOnlyOnsiteMembersWithAShortTrip()
    {
        var morning = Sessions.Published(Deliveries.Hybrid());
        var afternoon = Sessions.InCharleroi();
        var day = afternoon.Session.Occurrences.Single();
        await StoreAsync(morning);
        await StoreAsync(afternoon);
        var participant = UserId.Generate();
        var teacher = UserId.Generate();
        var remote = UserId.Generate();
        var seat = await EnrollAsync(morning.Session.Id, participant, DeliveryChoice.Remote);
        await ChangeSeatAsync(morning.Session.Id, seat, morning.Session.OnlyOccurrenceId(), DeliveryChoice.Onsite);
        await EnrollAsync(morning.Session.Id, remote);
        await EnrollAsync(afternoon.Session.Id, remote, DeliveryChoice.Remote);
        await EnrollAsync(afternoon.Session.Id, participant);
        await EnrollAsync(afternoon.Session.Id, teacher);
        _trainers.Setup(query => query.FindAccountIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, Guid> { [morning.Session.TrainerId.Value] = teacher.Value });

        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);
        var conflicts = await query.GetOverlappingCommitmentsAsync(afternoon.Session.Id.Value, day.Id.Value,
            day.Schedule.StartsAt, day.Schedule.EndsAt, CancellationToken.None);

        conflicts.Travel.Keys.Should().BeEquivalentTo([participant.Value, teacher.Value]);
        conflicts.Travel[participant.Value].Should().Contain("Charleroi").And.Contain("15/60 min");
        var stale = await query.GetOverlappingCommitmentsAsync(afternoon.Session.Id.Value, day.Id.Value,
            day.Schedule.StartsAt.AddMinutes(-1), day.Schedule.EndsAt, CancellationToken.None);
        stale.Travel.Should().BeEmpty();
        var teaching = await new TrainingSessionRepository(context).GetAppointmentsAsync(teacher, morning.Session.TrainerId,
            afternoon.Session.Id);
        teaching.Should().ContainSingle().Which.Location.Should().Be(morning.Session.Delivery!.Location);
    }

    /// <summary>Only a current appointment can trigger a warning for participants with another class.</summary>
    [Fact]
    public async Task SimultaneousClasses_IdentifyTheAffectedMembersAndAssignedTeachers()
    {
        var moved = Sessions.Published();
        var other = Sessions.Published();
        var member = UserId.Generate();
        var day = moved.Session.Occurrences.Single();
        await StoreAsync(moved);
        await StoreAsync(other);
        await EnrollAsync(moved.Session.Id, member);
        await EnrollAsync(moved.Session.Id, UserId.Generate());
        await EnrollAsync(other.Session.Id, member);

        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);
        var conflicts = await query.GetOverlappingCommitmentsAsync(moved.Session.Id.Value, day.Id.Value,
            day.Schedule.StartsAt, day.Schedule.EndsAt, CancellationToken.None);

        conflicts.Participants.Should().Equal(member.Value);
        conflicts.Trainers.Should().Equal(other.Session.TrainerId.Value);
        var stale = await query.GetOverlappingCommitmentsAsync(moved.Session.Id.Value, day.Id.Value,
            day.Schedule.StartsAt.AddMinutes(1), day.Schedule.EndsAt, CancellationToken.None);
        stale.Participants.Should().BeEmpty();
        stale.Trainers.Should().BeEmpty();
    }

    /// <summary>
    /// The accounts holding a seat, answer with their address, name and language.
    /// </summary>
    [Fact]
    public async Task TheAccountsHoldingASeat_AnswerWithTheirAddressNameAndLanguage()
    {
        var sessionId = await APublishedSessionAsync();
        var named = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        var unnamed = await AnAccountAsync("grace@example.org", name: null, language: null);
        await EnrollAsync(sessionId, named);
        await EnrollAsync(sessionId, unnamed);

        var participants = await AskAsync(sessionId);

        participants.Should().BeEquivalentTo(
        [
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = named.Value },
            new ParticipantAccountDto("grace@example.org", null, null, null) { AccountId = unnamed.Value }
        ]);
        participants.Single(participant => participant.Firstname is null).Addressee
            .Should().Be("grace@example.org", "a member who states no name is greeted by the address written to");
    }

    /// <summary>A canceled, finished or ordinary session must not generate a reassurance.</summary>
    [Fact]
    public async Task Maintenance_UsesTheCurrentStartAndStopsAfterCancellation()
    {
        var planned = Sessions.PublishedOverTwoDays();
        var sessionId = await StoreAsync(planned);
        var member = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        var enrollment = await EnrollAsync(sessionId, member);
        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);

        (await query.GetMaintainedSessionAsync(sessionId.Value, Moments.Now)).Should().BeNull();
        var sessions = new TrainingSessionRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;
        var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(session.TrainerId))!;
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();
        sessions.Update(session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        var current = await query.GetMaintainedSessionAsync(sessionId.Value, Moments.Now);
        current!.TrainingId.Should().Be(planned.Session.TrainingId.Value);
        current.StartsAt.Should().Be(planned.Session.Occurrences.Min(day => day.Schedule.StartsAt));
        current.Participants.Select(account => account.AccountId).Should().Equal([member.Value]);
        var end = planned.Session.Occurrences.Max(day => day.Schedule.EndsAt);
        (await query.GetMaintainedSessionAsync(sessionId.Value, end)).Should().BeNull();

        await CancelAsync(sessionId, enrollment);

        (await query.GetMaintainedSessionAsync(sessionId.Value, Moments.Now)).Should().BeNull();
    }

    /// <summary>
    /// NOT-36. A class called off is told to whoever had enrolled before, while they still take part:
    /// neither whoever withdrew nor whoever enrolled since ever expected it.
    /// </summary>
    [Fact]
    public async Task ACanceledClass_ReachesWhoeverWasPromisedIt()
    {
        var planned = Sessions.PublishedOverTwoDays();
        var day = planned.Session.Occurrences.First();
        var sessionId = await StoreAsync(planned);
        var expecting = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        await EnrollAsync(sessionId, expecting);
        var left = await AnAccountAsync("alan@example.org", ("Alan", "Turing"), "en");
        await WithdrawAsync(sessionId, await EnrollAsync(sessionId, left));
        await ChangeSessionAsync(sessionId, (session, calendar) => TrainingSessionPlanningDomainService.CancelOccurrence(
            session, calendar, day.Id, Cancellations.ByTheTrainer(Moments.Now.AddTicks(-1)), []));
        await using (var early = _store.OpenSession())
        {
            (await new ParticipantAccountQuery(early, _identity, _trainers.Object, _clock.Object)
                .GetForOccurrenceCancellationAsync(sessionId.Value, day.Id.Value)).Should().BeEmpty("nobody had enrolled yet");
        }

        var second = Sessions.PublishedOverTwoDays();
        var called = second.Session.Occurrences.First();
        var secondId = await StoreAsync(second);
        await EnrollAsync(secondId, expecting);
        await WithdrawAsync(secondId, await EnrollAsync(secondId, left));
        await ChangeSessionAsync(secondId, (session, calendar) => TrainingSessionPlanningDomainService.CancelOccurrence(
            session, calendar, called.Id, Cancellations.ByTheTrainer(Moments.Now.AddHours(1)), []));

        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);
        (await query.GetForOccurrenceCancellationAsync(secondId.Value, called.Id.Value))
            .Select(account => account.EmailAddress).Should().Equal("ada@example.org");
        (await query.GetForOccurrenceCancellationAsync(secondId.Value, second.Session.Occurrences.Last().Id.Value))
            .Should().BeEmpty("that class still takes place");
    }

    /// <summary>
    /// FIN-02, NOT-05, NOT-36, NOT-37. The notices that speak of a refund read whether each seat has a
    /// price from its enrollment. An enrollment that is not this member's, or is gone, claims none.
    /// </summary>
    [Theory]
    [InlineData(450, true)]
    [InlineData(0, false)]
    public async Task TheNoticesAboutARefund_ReadWhetherTheSeatHasAPrice(int amount, bool hasAPrice)
    {
        var planned = Sessions.PublishedOverTwoDays();
        planned.Session.ChangePrice(Price.Create(amount, 21).ShouldBeSuccess()).ShouldBeSuccess();
        var days = planned.Session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var sessionId = await StoreAsync(planned);
        var member = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        var enrollmentId = await EnrollAsync(sessionId, member);
        await ChangeSessionAsync(sessionId, (session, calendar) => TrainingSessionPlanningDomainService.CancelOccurrence(
            session, calendar, days[0].Id, Cancellations.ByTheTrainer(Moments.Now.AddHours(1)), []));

        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);

        (await query.GetForOccurrenceCancellationAsync(sessionId.Value, days[0].Id.Value))
            .Should().ContainSingle().Which.SeatHasAPrice.Should().Be(hasAPrice);
        (await query.GetForRescheduleAsync(sessionId.Value, days[1].Id.Value))
            .Should().ContainSingle().Which.SeatHasAPrice.Should().Be(hasAPrice);
        (await query.GetByEnrollmentIdAsync(enrollmentId.Value, member.Value)).Should().Be(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = member.Value, SeatHasAPrice = hasAPrice });
        (await query.GetByEnrollmentIdAsync(Guid.CreateVersion7(), member.Value))!.SeatHasAPrice.Should().BeFalse();
        (await query.GetByEnrollmentIdAsync(enrollmentId.Value, Guid.CreateVersion7())).Should().BeNull();
    }

    /// <summary>
    /// NOT-57. The warning of a removed answer reaches its author alone, with the training. An author retention forgot and
    /// an erased account are not written to.
    /// </summary>
    [Fact]
    public async Task ARemovedAnswer_NamesItsAuthorToTheNoticeAlone()
    {
        var completedAt = Moments.Now.AddDays(31);
        var member = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        var ada = new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = member.Value };
        var surveyed = await PublishedSessions.SurveyedAsync(_store, Domain.TrainerId.Generate(), 2, completedAt, member);
        var removed = new List<RemovedAnswer>();
        foreach (var enrollment in surveyed.Present)
        {
            await PublishedSessions.AnswerAsync(_store, surveyed, enrollment, completedAt, "Idiot.");
            removed.Add(await PublishedSessions.RemoveAnswerAsync(_store, enrollment, completedAt));
        }

        (await AskAsync(removed[0].Id)).Should().Be(new WarnedAuthorDto(ada, surveyed.Session.TrainingId.Value, true,
            new RemovalCostDto(1, completedAt.AddDays(90), null)));
        (await AskAsync(removed[1].Id)).Should().BeNull("this account is gone");
        (await AskAsync(RemovedAnswerId.Generate())).Should().BeNull();

        await using (var context = _store.OpenSession())
        {
            var repository = new RemovedAnswerRepository(context);
            var stored = (await repository.GetByIdAsync(removed[0].Id))!;
            stored.UnlinkAuthor().ShouldBeSuccess();
            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await AskAsync(removed[0].Id)).Should().BeNull("nobody is known to have written it");
    }

    /// <summary>
    /// AC-NOT-60. Each removal tells what counted at its own decision, even when its email leaves after the next ones: the
    /// second warning, the third with its suspension, and one during that suspension which costs nothing more.
    /// </summary>
    [Fact]
    public async Task ARemovedAnswer_TellsWhatItCostAtTheDecision()
    {
        var february = new DateTimeOffset(2027, 2, 1, 10, 0, 0, TimeSpan.Zero);
        var march = new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
        var may30 = new DateTimeOffset(2027, 5, 30, 10, 0, 0, TimeSpan.Zero);
        var member = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        await PublishedSessions.WarnAsync(_store, member, new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero));
        var removed = new List<RemovedAnswer>();
        foreach (var removedAt in new[] { february, march, new DateTimeOffset(2027, 4, 15, 10, 0, 0, TimeSpan.Zero) })
        {
            var completedAt = Moments.Now.AddDays(31);
            var surveyed = await PublishedSessions.SurveyedAsync(_store, Domain.TrainerId.Generate(), 1, completedAt, member);
            await PublishedSessions.AnswerAsync(_store, surveyed, surveyed.Present[0], completedAt, "Idiot.");
            removed.Add(await PublishedSessions.RemoveAnswerAsync(_store, surveyed.Present[0], removedAt));
        }

        (await AskAsync(removed[0].Id))!.Cost.Should().Be(new RemovalCostDto(2, february.AddDays(90), null));
        (await AskAsync(removed[1].Id))!.Cost.Should().Be(new RemovalCostDto(3, may30, may30));
        (await AskAsync(removed[2].Id))!.Cost.Should().Be(new RemovalCostDto(2, null, may30));

        await using (var context = _store.OpenSession())
        {
            var rights = new FeedbackRightRepository(context);
            rights.Delete((await rights.GetByMemberAsync(member))!);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await AskAsync(removed[1].Id))!.Cost.Should().Be(
            new RemovalCostDto(0, null, null), "an email that waited until everything ended still says the answer is gone");
    }

    private async Task<WarnedAuthorDto?> AskAsync(RemovedAnswerId id)
    {
        await using var context = _store.OpenSession();
        return await new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object).GetByRemovedAnswerIdAsync(id.Value);
    }

    /// <summary>
    /// NOT-30. A move is told to whoever is expected in the room that day, seat changes included,
    /// until a later move or the start of the class makes the notice useless.
    /// </summary>
    [Fact]
    public async Task AMovedClass_ReachesItsOnsiteParticipantsWhileItIsTheLatestMove()
    {
        var planned = Sessions.PublishedOverTwoDays();
        var days = planned.Session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var sessionId = await StoreAsync(planned);
        var onsite = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        await EnrollAsync(sessionId, onsite);
        var joined = await AnAccountAsync("grace@example.org", ("Grace", "Hopper"), "en");
        await ChangeSeatAsync(sessionId, await EnrollAsync(sessionId, joined, DeliveryChoice.Remote), days[0].Id, DeliveryChoice.Onsite);
        var stayedHome = await AnAccountAsync("alan@example.org", ("Alan", "Turing"), "en");
        await ChangeSeatAsync(sessionId, await EnrollAsync(sessionId, stayedHome), days[0].Id, DeliveryChoice.Remote);
        await WithdrawAsync(sessionId, await EnrollAsync(sessionId, await AnAccountAsync("barbara@example.org", ("Barbara", "Liskov"), "en")));
        await using (var asking = _store.OpenSession())
        {
            var session = (await new TrainingSessionRepository(asking).GetPublishedAsync(sessionId))!;
            var enrollments = await new EnrollmentRepository(asking).GetConfirmedBySessionAsync(sessionId);
            Accommodations.Ask(session, enrollments.Single(item => item.SeatHeldOn(days[0].Id) == DeliveryChoice.Remote)).ShouldBeSuccess();
            Accommodations.Ask(session, enrollments.First(item => item.SeatHeldOn(days[0].Id) == DeliveryChoice.Onsite),
                Moments.Now.AddMinutes(30)).ShouldBeSuccess();
            await new SchedulingUnitOfWork(asking).SaveChangesAsync();
        }

        (await ReadAsync(Moments.Now)).Should().BeNull("nothing moved");

        await MoveAsync("Rue Haute 3", Moments.Now);

        var moved = (await ReadAsync(Moments.Now))!;
        moved.Participants.Select(account => account.EmailAddress).Should().BeEquivalentTo("ada@example.org", "grace@example.org");
        moved.MayFollowRemotely.Should().BeTrue();
        moved.TrainersWithRequestsToCheck.Should().BeEmpty(
            "one follows remotely, the other agreed after the move (ENR-89)");
        moved.Class.Schedule.StartsAt.Should().Be(days[0].Schedule.StartsAt);
        moved.Class.Access.Street.Should().Be("Rue Haute 3");
        (await ReadAsync(Moments.Now.AddMinutes(5))).Should().BeNull("no move was confirmed then");
        _clock.Setup(clock => clock.GetUtcNow()).Returns(days[0].Schedule.StartsAt);
        (await ReadAsync(Moments.Now)).Should().BeNull("the class has started");
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        await MoveAsync("Rue Basse 4", Moments.Now.AddHours(1));
        (await ReadAsync(Moments.Now)).Should().BeNull("the later move has its own notice");
        var movedAgain = (await ReadAsync(Moments.Now.AddHours(1)))!;
        movedAgain.Class.Access.Street.Should().Be("Rue Basse 4");
        movedAgain.TrainersWithRequestsToCheck.Should().ContainSingle("its responsible trainer teaches that class");

        Task MoveAsync(string street, DateTimeOffset now) => ChangeSessionAsync(sessionId, (session, calendar) =>
            TrainingSessionPlanningDomainService.ChangeVenue(session, calendar, days[0].Id, Deliveries.Elsewhere(street: street),
                Deliveries.BurstPipe(), UserId.Generate(), now));

        async Task<VenueChangeRecipientsDto?> ReadAsync(DateTimeOffset changedAt)
        {
            await using var context = _store.OpenSession();
            return await new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object)
                .GetForVenueChangeAsync(sessionId.Value, days[0].Id.Value, changedAt);
        }
    }

    /// <summary>
    /// ENR-89, NOT-45. The new place of a class missed on break leaves its trainer nothing to check, until
    /// the participant returns early.
    /// </summary>
    [Fact]
    public async Task AMovedClass_LeavesNothingToCheckForAParticipantOnBreak()
    {
        var planned = Sessions.PublishedWeekly(3);
        var missed = planned.Session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ElementAt(1).Id;
        var sessionId = await StoreAsync(planned);
        await EnrollAsync(sessionId, await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr"));
        var away = await EnrollAsync(sessionId, await AnAccountAsync("grace@example.org", ("Grace", "Hopper"), "en"));
        await DecideAsync((session, enrollment) => Accommodations.Ask(session, enrollment)
            .Bind(() => Breaks.Take(session, enrollment, missed: 1, back: 2)));
        await ChangeSessionAsync(sessionId, (session, calendar) => TrainingSessionPlanningDomainService.ChangeVenue(
            session, calendar, missed, Deliveries.Elsewhere(), Deliveries.BurstPipe(), UserId.Generate(), Moments.Now.AddHours(1)));

        var moved = await ReadAsync();
        moved.Participants.Select(account => account.EmailAddress).Should().Equal("ada@example.org");
        moved.TrainersWithRequestsToCheck.Should().BeEmpty();

        await DecideAsync((session, enrollment) => EnrollmentDomainService.ReturnFromBreak(session, enrollment, Moments.Now.AddHours(2)));

        (await ReadAsync()).TrainersWithRequestsToCheck.Should().ContainSingle();

        async Task DecideAsync(Func<TrainingSession, Enrollment, Result> decide)
        {
            await using var context = _store.OpenSession();
            var session = (await new TrainingSessionRepository(context).GetPublishedAsync(sessionId))!;
            decide(session, (await new EnrollmentRepository(context).GetByIdAsync(away))!).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        async Task<VenueChangeRecipientsDto> ReadAsync()
        {
            await using var context = _store.OpenSession();
            return (await new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object)
                .GetForVenueChangeAsync(sessionId.Value, missed.Value, Moments.Now.AddHours(1)))!;
        }
    }

    // One decision about the session and its trainer's calendar, loaded and saved as a use case does.
    private async Task ChangeSessionAsync(TrainingSessionId sessionId, Func<TrainingSession, TrainerCalendar, Result> decide)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var calendars = new TrainerCalendarRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;
        var calendar = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;
        decide(session, calendar).ShouldBeSuccess();
        sessions.Update(session);
        calendars.Update(calendar);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>An undated postponement supersedes a queued reassurance, even if another class still has a date.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Maintenance_AnUndatedPostponementTakesPriorityOverReassurance(bool multipleClasses)
    {
        var planned = multipleClasses ? Sessions.PublishedOverTwoDays() : Sessions.Published();
        var sessionId = await StoreAsync(planned);
        var member = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        await EnrollAsync(sessionId, member);
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var calendars = new TrainerCalendarRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;
        var calendar = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;
        var day = session.Occurrences.MaxBy(item => item.Schedule.StartsAt)!;
        TrainingSessionPlanningDomainService.WithdrawTraining(session, calendar, TrainingWithdrawal.Reversible, Moments.Now)
            .ShouldBeSuccess();
        sessions.Update(session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        var now = Moments.Now.AddHours(1);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, now).ShouldBeSuccess();
        sessions.Update(session);
        calendars.Update(calendar);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        await using var delivery = _store.OpenSession();
        var query = new ParticipantAccountQuery(delivery, _identity, _trainers.Object, _clock.Object);
        var recipients = await query.GetForPostponementAsync(sessionId.Value, day.Id.Value, day.Schedule.StartsAt);
        recipients.Select(account => account.AccountId).Should().Equal([member.Value]);
        (await query.GetMaintainedSessionAsync(sessionId.Value, now)).Should().BeNull();
    }

    /// <summary>A delayed warning must not tell participants to skip a class restored to its original time.</summary>
    [Fact]
    public async Task Postponement_RestoringTheOriginalTimeSuppressesAnOldWarning()
    {
        var planned = Sessions.Published();
        var (session, calendar) = planned;
        var day = session.Occurrences.Single();
        var original = day.Schedule;
        var trainer = UserId.Generate();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id, Moments.ScheduleIn(32),
            RescheduleReason.Unforeseen, trainer, Moments.Now.AddHours(1)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id, original,
            RescheduleReason.Unforeseen, trainer, Moments.Now.AddHours(2)).ShouldBeSuccess();
        var sessionId = await StoreAsync(planned);
        var member = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        await EnrollAsync(sessionId, member);
        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);

        var recipients = await query.GetForPostponementAsync(sessionId.Value, day.Id.Value, original.StartsAt);

        recipients.Should().BeEmpty();
    }

    /// <summary>Only a published session with a pending postponement still needs an undated notice.</summary>
    [Fact]
    public async Task Postponement_StopsReachingAccountsAfterAMoveOrCancellation()
    {
        var planned = Sessions.PublishedOverTwoDays();
        var day = planned.Session.Occurrences.First();
        var start = day.Schedule.StartsAt;
        TrainingSessionPlanningDomainService.PostponeWithoutDate(planned.Session, planned.Calendar, day.Id, Moments.Now)
            .ShouldBeSuccess();
        var sessionId = await StoreAsync(planned);
        var member = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        var enrollment = await EnrollAsync(sessionId, member);
        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);

        var current = await query.GetForPostponementAsync(sessionId.Value, day.Id.Value, start);
        current.Select(account => account.AccountId).Should().Equal([member.Value]);
        var old = await query.GetForPostponementAsync(sessionId.Value, day.Id.Value, start.AddDays(-1));
        old.Should().BeEmpty();

        await CancelAsync(sessionId, enrollment);

        (await query.GetForPostponementAsync(sessionId.Value, day.Id.Value, start)).Should().BeEmpty();
    }

    /// <summary>
    /// A withdrawn seat, another session's participant and an account with no address, are left out.
    /// </summary>
    [Fact]
    public async Task AWithdrawnSeat_AnotherSessionAndAnAccountWithNoAddress_AreLeftOut()
    {
        var sessionId = await APublishedSessionAsync();
        var otherSessionId = await APublishedSessionAsync();
        var kept = await AnAccountAsync("kept@example.org", ("Kept", "Member"), "en");
        var withdrawn = await AnAccountAsync("withdrawn@example.org", ("Gone", "Member"), "en");
        var elsewhere = await AnAccountAsync("elsewhere@example.org", ("Other", "Member"), "en");
        var silent = await AnAccountAsync(email: null, ("No", "Address"), "en");
        await EnrollAsync(sessionId, kept);
        await WithdrawAsync(sessionId, await EnrollAsync(sessionId, withdrawn));
        await EnrollAsync(otherSessionId, elsewhere);
        await EnrollAsync(sessionId, silent);

        var participants = await AskAsync(sessionId);

        participants.Select(participant => participant.EmailAddress).Should().Equal(["kept@example.org"]);
    }

    /// <summary>An excluded participant receives neither session notices nor remote room updates.</summary>
    [Fact]
    public async Task Exclusion_RemovesOnlyTheExcludedParticipantFromBothRecipientLists()
    {
        var sessionId = await APublishedSessionAsync(Deliveries.Hybrid());
        var kept = await AnAccountAsync("kept@example.org", ("Kept", "Member"), "en");
        var excluded = await AnAccountAsync("excluded@example.org", ("Former", "Member"), "fr");
        await EnrollAsync(sessionId, kept, DeliveryChoice.Remote);
        var enrollmentId = await EnrollAsync(sessionId, excluded, DeliveryChoice.Remote);
        var motive = ExclusionMotive.Create("Theft", "The justified decision").ShouldBeSuccess();

        await ChangeAsync(sessionId, enrollmentId, (session, enrollment) =>
            EnrollmentDomainService.Exclude(session, enrollment, UserId.Generate(), session.TrainerId, false,
                motive, session.Occurrences.Min(day => day.FirstStart)));

        var recipients = await AskAsync(sessionId);
        recipients.Select(account => account.EmailAddress).Should().Equal(["kept@example.org"]);
        await using var context = _store.OpenSession();
        var remote = await new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object)
            .GetRemoteByTrainingSessionIdAsync(sessionId.Value);
        remote.Select(account => account.EmailAddress).Should().Equal(["kept@example.org"]);
    }

    /// <summary>
    /// A seat ended with its canceled session is still written to: the cancellation notice is for
    /// exactly those participants (ADR 0135).
    /// </summary>
    [Fact]
    public async Task ASeatEndedWithItsCanceledSession_IsStillWrittenTo()
    {
        var sessionId = await APublishedSessionAsync();
        var participant = await AnAccountAsync("told@example.org", ("Told", "Member"), "en");
        var enrollmentId = await EnrollAsync(sessionId, participant);

        await CancelAsync(sessionId, enrollmentId);

        var participants = await AskAsync(sessionId);
        participants.Select(account => account.EmailAddress).Should().Equal(["told@example.org"]);
        participants.Single().CanceledEnrollmentId.Should().Be(enrollmentId.Value);
    }

    /// <summary>
    /// One member's account answers with its address, name and language; an account with no
    /// address, or none at all, answers nothing (ADR 0136).
    /// </summary>
    [Fact]
    public async Task OneMember_AnswersTheirAccount_OrNothingWhenThereIsNoAddress()
    {
        var named = await AnAccountAsync("ada@example.org", ("Ada", "Lovelace"), "fr");
        var silent = await AnAccountAsync(email: null, ("No", "Address"), "en");
        await using var context = _store.OpenSession();
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object);

        (await query.GetByParticipantIdAsync(named.Value))
            .Should().Be(new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = named.Value });
        (await query.GetByParticipantIdAsync(silent.Value)).Should().BeNull();
        (await query.GetByParticipantIdAsync(Guid.NewGuid())).Should().BeNull();
    }

    /// <summary>
    /// The remote room's participants, are those holding a confirmed seat in it: a seat on site and
    /// a remote seat given back are left out (ADR 0139).
    /// </summary>
    [Fact]
    public async Task TheRemoteRoom_IsTheConfirmedRemoteSeats()
    {
        var sessionId = await APublishedSessionAsync(Deliveries.Hybrid());
        var remote = await AnAccountAsync("remote@example.org", ("Remote", "Member"), "fr");
        var onsite = await AnAccountAsync("onsite@example.org", ("Onsite", "Member"), "en");
        var gone = await AnAccountAsync("gone@example.org", ("Gone", "Member"), "en");
        await EnrollAsync(sessionId, remote, DeliveryChoice.Remote);
        await EnrollAsync(sessionId, onsite);
        await WithdrawAsync(sessionId, await EnrollAsync(sessionId, gone, DeliveryChoice.Remote));
        await using var context = _store.OpenSession();

        var participants = await new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object)
            .GetRemoteByTrainingSessionIdAsync(sessionId.Value);

        participants.Should().Equal([new ParticipantAccountDto("remote@example.org", "Remote", "Member", "fr") { AccountId = remote.Value }]);
    }

    /// <summary>
    /// The remote room's participants, are whoever follows at least one day remotely: a participant
    /// enrolled for the room who gave one day's seat back is written to, and one enrolled remotely
    /// who moved every day to the room is not (ADR 0142).
    /// </summary>
    [Fact]
    public async Task TheRemoteRoom_IsWhoeverFollowsADayRemotely()
    {
        var planned = Sessions.PublishedOverTwoDays();
        var days = planned.Session.Occurrences.Select(occurrence => occurrence.Id).ToArray();
        var sessionId = await StoreAsync(planned);
        var oneDayRemote = await AnAccountAsync("one-day@example.org", ("One", "Day"), "fr");
        var everyDayInTheRoom = await AnAccountAsync("room@example.org", ("Every", "Day"), "en");
        var fromTheRoom = await EnrollAsync(sessionId, oneDayRemote);
        var fromTheRemoteRoom = await EnrollAsync(sessionId, everyDayInTheRoom, DeliveryChoice.Remote);
        await ChangeSeatAsync(sessionId, fromTheRoom, days[0], DeliveryChoice.Remote);
        await ChangeSeatAsync(sessionId, fromTheRemoteRoom, days[0], DeliveryChoice.Onsite);
        await ChangeSeatAsync(sessionId, fromTheRemoteRoom, days[1], DeliveryChoice.Onsite);
        await using var context = _store.OpenSession();

        var participants = await new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object)
            .GetRemoteByTrainingSessionIdAsync(sessionId.Value);

        participants.Should().Equal([new ParticipantAccountDto("one-day@example.org", "One", "Day", "fr") { AccountId = oneDayRemote.Value }]);
    }

    /// <summary>
    /// A session nobody joined, answers no account.
    /// </summary>
    [Fact]
    public async Task ASessionNobodyJoined_AnswersNoAccount()
    {
        var sessionId = await APublishedSessionAsync();

        var participants = await AskAsync(sessionId);

        participants.Should().BeEmpty();
    }

    private async Task<IReadOnlyList<ParticipantAccountDto>> AskAsync(TrainingSessionId sessionId)
    {
        await using var context = _store.OpenSession();

        return await new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object).GetByTrainingSessionIdAsync(sessionId.Value);
    }

    private async Task<UserId> AnAccountAsync(string? email, (string First, string Last)? name, string? language)
    {
        var account = new IdentityUser<Guid>
        {
            Id = Guid.CreateVersion7(),
            UserName = $"member-{Guid.NewGuid():N}",
            Email = email,
            SecurityStamp = Guid.NewGuid().ToString(),
        };
        _identity.Users.Add(account);

        if (name is { } given)
        {
            _identity.Add(new AccountName(account.Id, given.First, given.Last));
        }

        if (language is not null)
        {
            _identity.Add(new AccountLanguage(account.Id, language));
        }

        await _identity.SaveChangesAsync();

        return UserId.Create(account.Id);
    }

    private Task<TrainingSessionId> APublishedSessionAsync(DeliveryConfiguration? delivery = null)
        => StoreAsync(Sessions.Published(delivery));

    private async Task<TrainingSessionId> StoreAsync(PlannedSession planned)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(planned.Calendar);
        new TrainingSessionRepository(context).Add(planned.Session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return planned.Session.Id;
    }

    private async Task<EnrollmentId> EnrollAsync(
        TrainingSessionId sessionId,
        UserId participant,
        DeliveryChoice? seat = null)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var enrollments = new EnrollmentRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;

        var enrollment = (await EnrollmentDomainService.EnrollAsync(
            session,
            EnrollmentId.Generate(),
            participant,
            null,
            seat ?? DeliveryChoice.Onsite,
            new ParticipantVerifications(),
            enrollments,
            Moments.Now)).ShouldBeSuccess();
        sessions.Update(session);
        enrollments.Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return enrollment.Id;
    }

    private async Task CancelAsync(TrainingSessionId sessionId, EnrollmentId enrollmentId)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var calendars = new TrainerCalendarRepository(context);
        var enrollments = new EnrollmentRepository(context);
        var session = (await sessions.GetByIdAsync(sessionId))!;
        var calendar = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;
        var enrollment = (await enrollments.GetByIdAsync(enrollmentId))!;

        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        sessions.Update(session);
        calendars.Update(calendar);
        enrollments.Update(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private Task WithdrawAsync(TrainingSessionId sessionId, EnrollmentId enrollmentId)
        => ChangeAsync(sessionId, enrollmentId, (session, enrollment) =>
            EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now));

    private Task ChangeSeatAsync(TrainingSessionId sessionId, EnrollmentId enrollmentId, TrainingOccurrenceId day, DeliveryChoice seat)
        => ChangeAsync(sessionId, enrollmentId, (session, enrollment) =>
            EnrollmentDomainService.ChangeSeat(session, enrollment, day, seat, Moments.Now));

    // One decision of the enrollments' domain service, loaded and saved as a use case does.
    private async Task ChangeAsync(
        TrainingSessionId sessionId,
        EnrollmentId enrollmentId,
        Func<TrainingSession, Enrollment, Result> decide)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var enrollments = new EnrollmentRepository(context);
        var session = (await sessions.GetPublishedAsync(sessionId))!;
        var enrollment = (await enrollments.GetByIdAsync(enrollmentId))!;

        decide(session, enrollment).ShouldBeSuccess();
        sessions.Update(session);
        enrollments.Update(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }
}
