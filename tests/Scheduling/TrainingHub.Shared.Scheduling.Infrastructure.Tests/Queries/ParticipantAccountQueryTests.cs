using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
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
    private readonly SqliteConnection _identityConnection = new("DataSource=:memory:");
    private SchedulingStore _store = null!;
    private TrainingIdentityDbContext _identity = null!;

    /// <summary>Builds both databases this test runs against.</summary>
    public async Task InitializeAsync()
    {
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
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object);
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
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object);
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
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object);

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
        var query = new ParticipantAccountQuery(delivery, _identity, _trainers.Object);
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
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object);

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
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object);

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
        var remote = await new ParticipantAccountQuery(context, _identity, _trainers.Object)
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
        var query = new ParticipantAccountQuery(context, _identity, _trainers.Object);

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

        var participants = await new ParticipantAccountQuery(context, _identity, _trainers.Object)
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

        var participants = await new ParticipantAccountQuery(context, _identity, _trainers.Object)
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

        return await new ParticipantAccountQuery(context, _identity, _trainers.Object).GetByTrainingSessionIdAsync(sessionId.Value);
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
