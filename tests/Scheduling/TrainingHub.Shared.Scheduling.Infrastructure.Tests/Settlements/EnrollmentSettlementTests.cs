using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Settlements;

/// <summary>
/// <see cref="EnrollmentSettlement"/> against the real repositories, judged on what a second
/// session reads back (ADR 0121).
/// </summary>
/// <remarks>
/// The sessions built here close their enrollment twenty days after <see cref="Moments.Now"/>, ask
/// for two participants, and take place in thirty days or more.
/// </remarks>
public sealed class EnrollmentSettlementTests : IAsyncLifetime
{
    private static readonly DateTimeOffset AfterTheClose = Moments.Now.AddDays(21);

    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// Once the enrollment closed, a session below its minimum is canceled and frees its hours, one
    /// at its minimum is confirmed, and a draft is left alone.
    /// </summary>
    [Fact]
    public async Task OnceClosed_CancelsBelowTheMinimum_ConfirmsAtIt_AndLeavesDraftsAlone()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var lonely = Planned(calendar, days: 30, participants: 1);
        var full = Planned(calendar, days: 31, participants: 2);
        var draft = Planned(calendar, days: 32, publish: false);
        await StoreAsync(calendar, lonely, full, draft);

        var settled = await SettleAsync(AfterTheClose);

        settled.Should().Be(2, "the draft is not due");
        var canceled = (await ReadAsync(lonely.Id))!;
        canceled.Status.Should().Be(TrainingSessionStatus.Canceled);
        canceled.EnrollmentSettled.Should().BeTrue();
        var confirmed = (await ReadAsync(full.Id))!;
        confirmed.Status.Should().Be(TrainingSessionStatus.Published);
        confirmed.EnrollmentSettled.Should().BeTrue();
        (await ReadAsync(draft.Id))!.EnrollmentSettled.Should().BeFalse();
        (await ReadCalendarAsync(calendar.Id)).Commitments
            .Select(commitment => commitment.TrainingSessionId)
            .Should().BeEquivalentTo([full.Id, draft.Id], "the canceled session gave its hours back");
    }

    /// <summary>
    /// Before the close nothing is due, and once settled a session never comes back.
    /// </summary>
    [Fact]
    public async Task NothingIsDueBeforeTheClose_AndNothingComesBackOnceSettled()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        await StoreAsync(calendar, Planned(calendar, days: 30, participants: 0));

        (await SettleAsync(Moments.Now)).Should().Be(0);
        (await SettleAsync(AfterTheClose)).Should().Be(1);
        (await SettleAsync(AfterTheClose.AddDays(1))).Should().Be(0);
    }

    /// <summary>
    /// A batch settles no more than it is asked to, the earliest closed first.
    /// </summary>
    [Fact]
    public async Task ABatch_SettlesNoMoreThanItIsAskedTo()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        await StoreAsync(calendar,
            Planned(calendar, days: 30, participants: 0),
            Planned(calendar, days: 31, participants: 0),
            Planned(calendar, days: 32, participants: 0));

        (await SettleAsync(AfterTheClose, batchSize: 2)).Should().Be(2);
        (await SettleAsync(AfterTheClose, batchSize: 2)).Should().Be(1);
    }

    /// <summary>The next poll skips a session confirmed by its first departure after the close.</summary>
    [Fact]
    public async Task AWithdrawalAfterTheClose_PersistsConfirmationBeforeTheNextPoll()
    {
        var (session, calendar) = Sessions.WithAnEnrollment();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session);

        await using (var context = _store.OpenSession())
        {
            var repository = new TrainingSessionRepository(context);
            var current = (await repository.GetByIdAsync(session.Id))!;
            current.ReleaseSeat(DeliveryChoice.Onsite, [], AfterTheClose).ShouldBeSuccess();
            repository.Update(current);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await SettleAsync(AfterTheClose.AddMinutes(1))).Should().Be(0);
        var stored = (await ReadAsync(session.Id))!;
        stored.Status.Should().Be(TrainingSessionStatus.Published);
        stored.EnrollmentSettled.Should().BeTrue();
        stored.Occupancy.Total.Should().Be(1);
        (await ReadCalendarAsync(calendar.Id)).Commitments.Should().ContainSingle();
    }

    private static TrainingSession Planned(TrainerCalendar calendar, int days, int participants = 0, bool publish = true)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();

        if (publish)
        {
            session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        }

        for (var seat = 0; seat < participants; seat++)
        {
            session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        }

        return session;
    }

    private async Task StoreAsync(TrainerCalendar calendar, params TrainingSession[] sessions)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        var repository = new TrainingSessionRepository(context);

        foreach (var session in sessions)
        {
            repository.Add(session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<int> SettleAsync(DateTimeOffset now, int batchSize = 50)
    {
        await using var context = _store.OpenSession();

        return await new EnrollmentSettlement(
                new TrainingSessionRepository(context),
                new TrainerCalendarRepository(context),
                new SchedulingUnitOfWork(context),
                new FixedClock(now))
            .SettleDueAsync(batchSize);
    }

    private async Task<TrainingSession?> ReadAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetByIdAsync(id);
    }

    private async Task<TrainerCalendar> ReadCalendarAsync(TrainerId trainerId)
    {
        await using var context = _store.OpenSession();

        return (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainerId))!;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>A late worker offers the next member a new deadline. A stale invitation stays invalid.</summary>
    [Fact]
    public async Task SettleDueAsync_DelayedPoll_AdvancesThePersistedWaitingList()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        var first = UserId.Generate();
        var second = UserId.Generate();
        foreach (var member in new[] { first, second })
        {
            (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
                new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        }

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(onsiteSeats: 3), Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session);
        var expires = Moments.Now.AddDays(3);
        await using var context = _store.OpenSession();
        var entries = new WaitingEntryQuery(context);
        var offer = await entries.GetAsync(session.Id.Value, first.Value, Moments.Now);
        offer!.ExpiresAt.Should().Be(expires);
        offer.Occurrences.Should().HaveCount(2);
        (await entries.GetAsync(session.Id.Value, first.Value, expires)).Should().BeNull();
        (await entries.GetAsync(session.Id.Value, second.Value, expires))!.ExpiresAt.Should().BeNull();

        await SettleAsync(expires.AddHours(1));

        (await entries.GetAsync(session.Id.Value, first.Value, expires)).Should().BeNull();
        (await entries.GetAsync(session.Id.Value, second.Value, expires.AddHours(1)))!
            .ExpiresAt.Should().Be(expires.AddHours(1).AddDays(3));
    }
}
