using AwesomeAssertions;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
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
        var underWay = PublishedSessions.Planned(calendar, days: 25);
        var toCome = PublishedSessions.Planned(calendar, days: 30);
        var erased = UserId.Create(Guid.NewGuid());
        var other = UserId.Create(Guid.NewGuid());
        var inUnderWay = PublishedSessions.Enroll(underWay, erased);
        var inToCome = PublishedSessions.Enroll(toCome, erased);
        var othersSeat = PublishedSessions.Enroll(toCome, other);
        Accommodations.Ask(underWay, inUnderWay).ShouldBeSuccess();
        Accommodations.Ask(toCome, inToCome).ShouldBeSuccess();
        Accommodations.Ask(toCome, othersSeat).ShouldBeSuccess();
        await StoreAsync(calendar, [underWay, toCome], [inUnderWay, inToCome, othersSeat]);

        // An hour into the first session's only occurrence, after enrollment closed for both.
        await DeliverAsync(
            new AccountErasedIntegrationEvent(erased.Value, "erased@example.com", "erased@example.com", null),
            Moments.Now.AddDays(25).AddHours(1));

        (await ReadAsync(inToCome.Id))!.Status.Should().Be(EnrollmentStatus.Withdrawn);
        (await ReadAsync(inUnderWay.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed, "a session under way keeps its history");
        (await ReadAsync(othersSeat.Id))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await ReadSessionAsync(toCome.Id))!.Occupancy.Total.Should().Be(1);
        (await ReadAsync(inToCome.Id))!.AccommodationRequest.Should().BeNull();
        (await ReadAsync(inUnderWay.Id))!.AccommodationRequest.Should().BeNull("practical needs are not history (ENR-88)");
        (await ReadAsync(othersSeat.Id))!.AccommodationRequest.Should().NotBeNull();
    }

    /// <summary>
    /// ENR-73. A request the trainer has not answered is closed with the account: with the seat before the
    /// session, on its own while it is under way.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnErasedAccount_LeavesNoRequestToAnswer(bool underWay)
    {
        var (session, calendar) = Sessions.PublishedWeekly();
        var erased = UserId.Generate();
        var enrollment = PublishedSessions.Enroll(session, erased);
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        EnrollmentDomainService.RequestBreak(session, enrollment, [BreakOccurrence.Create(days[1].Id, days[1].Schedule.StartsAt).ShouldBeSuccess()],
            BreakOccurrence.Create(days[2].Id, days[2].Schedule.StartsAt).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
        Accommodations.Ask(session, enrollment).ShouldBeSuccess();
        await StoreAsync(calendar, [session], [enrollment]);

        await DeliverAsync(new AccountErasedIntegrationEvent(erased.Value, "erased@example.com", "erased@example.com", null),
            underWay ? days[0].Schedule.EndsAt : Moments.Now);

        var stored = (await ReadAsync(enrollment.Id))!;
        stored.Status.Should().Be(underWay ? EnrollmentStatus.Confirmed : EnrollmentStatus.Withdrawn);
        stored.ParticipationBreaks.Should().ContainSingle().Which.IsPending.Should().BeFalse();
        stored.AccommodationRequest.Should().BeNull("both requests end with the account (ENR-88)");
    }

    /// <summary>FIN-26. The seat an erased account gives back is refunded as a withdrawal at that instant would be.</summary>
    /// <param name="daysBeforeTheStart">When the account is erased, counted from the first class.</param>
    /// <param name="refunded">Whether the enrollment is owed the agreed price.</param>
    [Theory]
    [InlineData(7, true)]
    [InlineData(6, false)]
    public async Task AnErasedAccount_IsRefundedAsAWithdrawalWouldBe(int daysBeforeTheStart, bool refunded)
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var toCome = PublishedSessions.Planned(calendar, days: 30);
        var erased = UserId.Generate();
        var enrollment = PublishedSessions.Enroll(toCome, erased);
        await StoreAsync(calendar, [toCome], [enrollment]);

        await DeliverAsync(new AccountErasedIntegrationEvent(erased.Value, "erased@example.com", "erased@example.com", null),
            Moments.Now.AddDays(30 - daysBeforeTheStart));

        var stored = (await ReadAsync(enrollment.Id))!;
        stored.Status.Should().Be(EnrollmentStatus.Withdrawn);
        stored.WithdrawalRefundDue.Should().Be(refunded ? enrollment.AgreedPrice : null);
    }

    /// <summary>FIN-26. A fact delivered after the refund deadline refunds an account erased before it, and not one erased after.</summary>
    /// <param name="hoursAfterTheDeadline">When the account was erased, counted from the refund deadline.</param>
    /// <param name="refunded">Whether the enrollment is owed the agreed price.</param>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(1, false)]
    public async Task AnErasedAccount_DeliveredLate_IsRefundedAsOnTheDayItWasErased(int hoursAfterTheDeadline, bool refunded)
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var toCome = PublishedSessions.Planned(calendar, days: 30);
        var erased = UserId.Generate();
        var enrollment = PublishedSessions.Enroll(toCome, erased);
        await StoreAsync(calendar, [toCome], [enrollment]);
        var deadline = Moments.Now.AddDays(23);

        await DeliverAsync(
            new AccountErasedIntegrationEvent(erased.Value, "erased@example.com", "erased@example.com", null,
                ErasedAt: deadline.AddHours(hoursAfterTheDeadline)),
            deadline.AddHours(5));

        var stored = (await ReadAsync(enrollment.Id))!;
        stored.WithdrawnAt.Should().Be(deadline.AddHours(5));
        stored.WithdrawalRefundDue.Should().Be(refunded ? enrollment.AgreedPrice : null);
    }

    /// <summary>The fact delivered twice leaves what the first delivery left.</summary>
    [Fact]
    public async Task AnErasedAccount_DeliveredTwice_LeavesWhatTheFirstDeliveryLeft()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var toCome = PublishedSessions.Planned(calendar, days: 30);
        var erased = UserId.Create(Guid.NewGuid());
        var enrollment = PublishedSessions.Enroll(toCome, erased);
        await StoreAsync(calendar, [toCome], [enrollment]);
        var fact = new AccountErasedIntegrationEvent(erased.Value, "erased@example.com", "erased@example.com", null);

        await DeliverAsync(fact, Moments.Now);
        await DeliverAsync(fact, Moments.Now);

        (await ReadAsync(enrollment.Id))!.Status.Should().Be(EnrollmentStatus.Withdrawn);
        (await ReadSessionAsync(toCome.Id))!.Occupancy.Total.Should().Be(0);
    }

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
                new MakeUpRepository(context),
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
