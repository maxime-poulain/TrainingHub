using AwesomeAssertions;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>
/// The consumer through which Scheduling answers an erased account: the seats it holds in sessions
/// not yet begun are given back, and every enrollment stays as history (ADR 0127).
/// </summary>
public sealed class EnrollmentErasureConsumerTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// An erased account gives back its seat in a session to come, keeps the one in a session under
    /// way, and leaves somebody else's alone.
    /// </summary>
    [Fact]
    public async Task AnErasedAccount_GivesBackTheSeatsOfSessionsToCome()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var underWay = Planned(calendar, days: 25);
        var toCome = Planned(calendar, days: 30);
        var erased = UserId.Create(Guid.NewGuid());
        var other = UserId.Create(Guid.NewGuid());
        var inUnderWay = Enroll(underWay, erased);
        var inToCome = Enroll(toCome, erased);
        var othersSeat = Enroll(toCome, other);
        await StoreAsync(calendar, [underWay, toCome], [inUnderWay, inToCome, othersSeat]);

        // An hour into the first session's only occurrence, after enrollment closed for both.
        await DeliverAsync(
            new AccountErasedIntegrationEvent(erased.Value, "erased@example.com", "erased@example.com", null),
            Moments.Now.AddDays(25).AddHours(1));

        (await ReadAsync(inToCome.Id))!.Status.Should().Be(EnrollmentStatus.Withdrawn);
        (await ReadAsync(inUnderWay.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed, "a session under way keeps its history");
        (await ReadAsync(othersSeat.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await ReadSessionAsync(toCome.Id))!.Occupancy.Total.Should().Be(1);
    }

    /// <summary>The fact delivered twice leaves what the first delivery left.</summary>
    [Fact]
    public async Task AnErasedAccount_DeliveredTwice_LeavesWhatTheFirstDeliveryLeft()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var toCome = Planned(calendar, days: 30);
        var erased = UserId.Create(Guid.NewGuid());
        var enrollment = Enroll(toCome, erased);
        await StoreAsync(calendar, [toCome], [enrollment]);
        var fact = new AccountErasedIntegrationEvent(erased.Value, "erased@example.com", "erased@example.com", null);

        await DeliverAsync(fact, Moments.Now);
        await DeliverAsync(fact, Moments.Now);

        (await ReadAsync(enrollment.Id))!.Status.Should().Be(EnrollmentStatus.Withdrawn);
        (await ReadSessionAsync(toCome.Id))!.Occupancy.Total.Should().Be(0);
    }

    private static TrainingSession Planned(TrainerCalendar calendar, int days)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null);
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldBeSuccess();
        session.ChangeDelivery(Deliveries.Onsite()).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(Moments.Now).ShouldBeSuccess();

        return session;
    }

    private static Enrollment Enroll(TrainingSession session, UserId participant)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                participant,
                null,
                DeliveryChoice.Onsite,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();

    private async Task StoreAsync(TrainerCalendar calendar, TrainingSession[] sessions, Enrollment[] enrollments)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        var sessionRepository = new TrainingSessionRepository(context);
        var enrollmentRepository = new EnrollmentRepository(context);

        foreach (var session in sessions)
        {
            sessionRepository.Add(session);
        }

        foreach (var enrollment in enrollments)
        {
            enrollmentRepository.Add(enrollment);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task DeliverAsync(AccountErasedIntegrationEvent fact, DateTimeOffset now)
    {
        await using var context = _store.OpenSession();

        await new WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler(
                new EnrollmentRepository(context),
                new TrainingSessionRepository(context),
                new SchedulingUnitOfWork(context),
                new FixedClock(now))
            .HandleAsync(fact, CancellationToken.None);
    }

    private async Task<Enrollment?> ReadAsync(EnrollmentId id)
    {
        await using var context = _store.OpenSession();

        return await new EnrollmentRepository(context).GetByIdAsync(id);
    }

    private async Task<TrainingSession?> ReadSessionAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetByIdAsync(id);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
