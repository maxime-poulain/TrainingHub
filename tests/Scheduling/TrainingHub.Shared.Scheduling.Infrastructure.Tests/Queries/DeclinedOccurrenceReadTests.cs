using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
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
/// ENR-65. A declined occurrence, read back from the database, holds nothing more of its former
/// participant: no appointment, notice, reminder or conflict, and its share of the price is due
/// (ADR 0196).
/// </summary>
public sealed class DeclinedOccurrenceReadTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Later = Moments.Now.AddHours(1);

    private readonly Mock<ITrainerAccountQuery> _trainers = new();
    private readonly Mock<TimeProvider> _clock = new();
    private readonly SqliteConnection _identityConnection = new("DataSource=:memory:");
    private SchedulingStore _store = null!;
    private TrainingIdentityDbContext _identity = null!;
    private TrainingSession _session = null!;
    private Enrollment _declining = null!;
    private Enrollment _staying = null!;
    private TrainingOccurrence _kept = null!;
    private TrainingOccurrence _declined = null!;

    /// <summary>Stores a session whose second day moved: one participant declined it, the other said nothing.</summary>
    public async Task InitializeAsync()
    {
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Later);
        _trainers.Setup(query => query.FindAccountIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, Guid>());
        _store = await SchedulingStore.CreateAsync();
        await _identityConnection.OpenAsync();
        _identity = new TrainingIdentityDbContext(new DbContextOptionsBuilder<TrainingIdentityDbContext>()
            .UseSqlite(_identityConnection).Options);
        await _identity.Database.EnsureCreatedAsync();

        (_session, var calendar) = Sessions.PublishedOverTwoDays();
        _declining = PublishedSessions.Enroll(_session, await AnAccountAsync("declining@example.org"));
        _staying = PublishedSessions.Enroll(_session, await AnAccountAsync("staying@example.org"));
        var days = _session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        (_kept, _declined) = (days[0], days[1]);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(_session, calendar, _declined.Id, Moments.ScheduleIn(40),
            RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(_session, _declining, _declined.Id, _declined.Schedule.StartsAt, Later).ShouldBeSuccess();

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(_session);
        new EnrollmentRepository(context).Add(_declining);
        new EnrollmentRepository(context).Add(_staying);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    /// <summary>Closes both databases.</summary>
    public async Task DisposeAsync()
    {
        await _identity.DisposeAsync();
        await _identityConnection.DisposeAsync();
        await _store.DisposeAsync();
    }

    /// <summary>The answer survives the round trip, and so does its absence.</summary>
    [Fact]
    public async Task TheAnswer_ComesBackFromTheDatabase()
    {
        await using var context = _store.OpenSession();
        var enrollments = new EnrollmentRepository(context);

        (await enrollments.GetByIdAsync(_declining.Id))!.DeclinedOccurrences.Should().Equal(_declining.DeclinedOccurrences);
        (await enrollments.GetByIdAsync(_staying.Id))!.DeclinedOccurrences.Should().BeEmpty();
    }

    /// <summary>NOT-37. The move is announced to whoever still attends, with the choice while it is open.</summary>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    public async Task TheMove_IsAnnouncedOnlyToWhoeverStillAttends(int ticksFromTheStart, bool mayDecline)
    {
        _clock.Setup(clock => clock.GetUtcNow()).Returns(_declined.Schedule.StartsAt.AddTicks(ticksFromTheStart));

        (await AskAsync(query => query.GetForRescheduleAsync(_session.Id.Value, _declined.Id.Value)))
            .Should().ContainSingle().Which.Should().Match<ParticipantAccountDto>(account =>
                account.EmailAddress == "staying@example.org" && account.MayDecline == mayDecline && account.SeatHasAPrice);
        (await AskAsync(query => query.GetForRescheduleAsync(_session.Id.Value, _kept.Id.Value)))
            .Should().HaveCount(2).And.OnlyContain(account => !account.MayDecline);
        (await AskAsync(query => query.GetForRescheduleAsync(Guid.CreateVersion7(), _kept.Id.Value))).Should().BeEmpty();
    }

    /// <summary>The declined hours are free: no commitment, appointment or conflict stands there.</summary>
    [Fact]
    public async Task TheDeclinedHours_AreFreeAgain()
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var none = TrainingSessionId.Generate();

        (await sessions.GetCommitmentsAsync(_declining.Participant, null, none)).Should().Equal(_kept.Schedule);
        (await sessions.GetCommitmentsAsync(_staying.Participant, null, none)).Should().BeEquivalentTo([_kept.Schedule, _declined.Schedule]);
        (await sessions.GetCommitmentsAsync(UserId.Generate(), _session.TrainerId, none)).Should().HaveCount(2);
        (await sessions.GetAppointmentsAsync(_declining.Participant, null, none)).Should().ContainSingle();
        (await sessions.GetAppointmentsAsync(_staying.Participant, null, none)).Should().HaveCount(2);

        var other = Sessions.Published();
        var theirs = other.Session.Occurrences.Single();
        var member = PublishedSessions.Enroll(other.Session, _declining.Participant);
        var neighbor = PublishedSessions.Enroll(other.Session, _staying.Participant);
        TrainingSessionPlanningDomainService.RescheduleOccurrence(other.Session, other.Calendar, theirs.Id, _declined.Schedule,
            RescheduleReason.Planned, UserId.Generate(), Later).ShouldBeSuccess();
        new TrainerCalendarRepository(context).Add(other.Calendar);
        sessions.Add(other.Session);
        new EnrollmentRepository(context).Add(member);
        new EnrollmentRepository(context).Add(neighbor);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        var conflicts = await AskAsync(query => query.GetOverlappingCommitmentsAsync(other.Session.Id.Value, theirs.Id.Value,
            theirs.Schedule.StartsAt, theirs.Schedule.EndsAt, CancellationToken.None));

        conflicts.Participants.Should().Equal(_staying.Participant.Value);
    }

    /// <summary>Only the participant who attends the class is reminded of it.</summary>
    [Fact]
    public async Task TheReminder_IsForWhoeverStillAttends()
    {
        var published = new List<IntegrationEvent>();
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        publisher.Setup(target => target.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) => published.Add(fact)).Returns(Task.CompletedTask);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(_declined.Schedule.StartsAt.AddHours(-24));
        await using var context = _store.OpenSession();

        var reminders = new OccurrenceReminders(
            new OccurrenceReminderLedger(context), publisher.Object, new SchedulingUnitOfWork(context), _clock.Object);
        await reminders.StageDueAsync(TimeSpan.FromHours(24), 10);

        published.OfType<TrainingOccurrenceReminderDueIntegrationEvent>().Should().ContainSingle()
            .Which.EnrollmentId.Should().Be(_staying.Id.Value);
    }

    /// <summary>Its share is due at the end to whoever declined it, though it was given to the others.</summary>
    [Fact]
    public async Task ItsShare_IsDueToWhoeverDeclinedIt()
    {
        await using (var context = _store.OpenSession())
        {
            var sheets = new AttendanceSheetRepository(context);
            foreach (var day in new[] { _kept, _declined })
            {
                var sheet = AttendanceSheet.Open(_session, day.Id, [_declining, _staying], day.Schedule.StartsAt).ShouldBeSuccess();
                sheet.Close(day.Schedule.EndsAt).ShouldBeSuccess();
                sheets.Add(sheet);
            }

            var stored = (await new TrainingSessionRepository(context).GetByIdAsync(_session.Id))!;
            stored.Complete([_kept.Id, _declined.Id]).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        var refunds = await new EnrollmentRefundQuery(read).GetByEnrollmentIdsAsync([_declining.Id.Value, _staying.Id.Value]);

        refunds[_declining.Id.Value].PartialRefundDue.Should().Be(272.25m);
        refunds.GetValueOrDefault(_staying.Id.Value)?.PartialRefundDue.Should().BeNull();
    }

    /// <summary>
    /// FIN-25. A canceled class is owed at the end to whoever enrolled before, and nothing to whoever
    /// enrolled once it was gone.
    /// </summary>
    [Fact]
    public async Task ACanceledClass_IsOwedToWhoeverHadItPromised()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var before = PublishedSessions.Enroll(session, UserId.Generate());
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.CancelOccurrence(
            session, calendar, days[1].Id, Cancellations.ByTheTrainer(Later), []).ShouldBeSuccess();
        var after = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Later.AddHours(1))).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(session, days[0].Id, [before, after], days[0].Schedule.StartsAt).ShouldBeSuccess();
        sheet.Close(days[0].Schedule.EndsAt).ShouldBeSuccess();
        session.Complete([days[0].Id]).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(before);
            new EnrollmentRepository(context).Add(after);
            new AttendanceSheetRepository(context).Add(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        var refunds = await new EnrollmentRefundQuery(read).GetByEnrollmentIdsAsync([before.Id.Value, after.Id.Value]);

        refunds[before.Id.Value].PartialRefundDue.Should().Be(272.25m);
        refunds[after.Id.Value].PartialRefundDue.Should().BeNull();
    }

    private async Task<T> AskAsync<T>(Func<IParticipantAccountQuery, Task<T>> ask)
    {
        await using var context = _store.OpenSession();
        return await ask(new ParticipantAccountQuery(context, _identity, _trainers.Object, _clock.Object));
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
