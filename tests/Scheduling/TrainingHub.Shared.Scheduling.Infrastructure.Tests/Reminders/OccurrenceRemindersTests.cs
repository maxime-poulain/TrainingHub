using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Reminders;

/// <summary>
/// Behavior covered for the batch that stages the reminders owed: one per confirmed enrollment and
/// occurrence, a day before it starts, once, whatever happens to the session meanwhile (ADR 0140).
/// </summary>
/// <remarks>
/// Against SQLite through the real model and the real ledger, so that what is owed is found by the
/// query a host runs and refused twice by the key a host writes. Only the publisher is a double:
/// it keeps the facts of a batch whose save went through.
/// </remarks>
public sealed class OccurrenceRemindersTests : IAsyncLifetime
{
    private static readonly TimeSpan ADay = TimeSpan.FromHours(24);
    private static readonly DateTimeOffset FirstDay = Moments.Now.AddDays(30);

    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A reminder, is staged once its occurrence is a day away, names what it is for, and is never
    /// staged twice.
    /// </summary>
    [Fact]
    public async Task AReminder_IsStagedADayBeforeItsOccurrence_AndNeverTwice()
    {
        var (session, calendar) = Planned(30);
        var enrollment = Enroll(session, Moments.Now);
        await StoreAsync(calendar, session, enrollment);

        (await StageAsync(FirstDay - ADay - TimeSpan.FromMinutes(1))).Should().BeEmpty("the occurrence is more than a day away");
        var staged = await StageAsync(FirstDay - ADay);
        var again = await StageAsync(FirstDay - ADay + TimeSpan.FromMinutes(1));

        staged.Should().ContainSingle().Which.Should().Be(new TrainingOccurrenceReminderDueIntegrationEvent(
            enrollment.Id.Value,
            session.Id.Value,
            session.OnlyOccurrenceId().Value,
            session.TrainingId.Value,
            session.TrainerId.Value,
            enrollment.Participant.Value,
            FirstDay));
        again.Should().BeEmpty("the ledger holds the reminder already");
    }

    /// <summary>No reminders or presumed delivery while the trainer search remains open.</summary>
    [Fact]
    public async Task AwaitingCover_DoesNotStageAReminderOrOpenAPresumedSheet()
    {
        var (session, calendar) = Planned(30);
        var enrollment = Enroll(session, Moments.Now);
        session.RequestReplacement([session.OnlyOccurrenceId()], Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session, enrollment);

        (await StageAsync(FirstDay - ADay)).Should().BeEmpty();
        await using var read = _store.OpenSession();
        var repository = new TrainingSessionRepository(read);
        (await repository.GetWithOverdueOccurrencesWithoutSheetsAsync(FirstDay.AddDays(8), 10)).Should().BeEmpty();
        (await repository.GetWithDueReplacementsAsync(FirstDay - ADay, 10)).Should().BeEmpty();
        var postponed = (await repository.GetWithDueReplacementsAsync(FirstDay, 10)).Single();
        postponed.ExpireReplacements(FirstDay).ShouldBeSuccess();
        repository.Update(postponed);
        await read.SaveChangesAsync();

        await using var verify = _store.OpenSession();
        (await new TrainingSessionRepository(verify).GetWithDueReplacementsAsync(FirstDay, 10)).Should().BeEmpty();
    }

    /// <summary>
    /// A day postponed without a new date is reminded of nothing, however often the batch runs
    /// around and past its former slot. Once a date is set it is reminded of the new start, a day
    /// before it and once (ENR-52, NOT-20, NOT-22, #310).
    /// </summary>
    [Fact]
    public async Task ADayPostponedWithoutANewDate_IsRemindedOfNothing_UntilItsNewStartIsADayAway()
    {
        var (session, calendar) = Planned(30);
        var enrollment = Enroll(session, Moments.Now);
        TrainingSessionPlanningDomainService
            .PostponeWithoutDate(session, calendar, session.OnlyOccurrenceId(), Moments.Now.AddDays(1))
            .ShouldBeSuccess();
        await StoreAsync(calendar, session, enrollment);

        (await StageAsync(FirstDay - ADay)).Should().BeEmpty("a former slot is no appointment");
        (await StageAsync(FirstDay - TimeSpan.FromHours(1))).Should().BeEmpty("a later batch finds nothing owed either");
        (await StageAsync(FirstDay.AddDays(3))).Should().BeEmpty("nor does one that runs after the former slot");

        await ChangeAsync(session.Id, (stored, itsCalendar) =>
            Move(stored, itsCalendar, toDay: 40, at: FirstDay.AddDays(3), RescheduleReason.Unforeseen));

        (await StageAsync(Moments.Now.AddDays(39) - TimeSpan.FromMinutes(1))).Should().BeEmpty("the new start is more than a day away");
        (await StageAsync(Moments.Now.AddDays(39))).Should().ContainSingle()
            .Which.StartsAt.Should().Be(Moments.Now.AddDays(40));
        (await StageAsync(Moments.Now.AddDays(39) + TimeSpan.FromMinutes(1))).Should().BeEmpty("the ledger holds the reminder already");
    }

    /// <summary>
    /// A confirmed enrollment is reminded; a withdrawn one is not.
    /// </summary>
    [Fact]
    public async Task OnlyAConfirmedEnrollment_IsReminded()
    {
        var (session, calendar) = Planned(30);
        var confirmed = Enroll(session, Moments.Now);
        var withdrawn = Enroll(session, Moments.Now);
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now.AddDays(1)).ShouldBeSuccess();
        await StoreAsync(calendar, session, confirmed, withdrawn);

        var staged = await StageAsync(FirstDay - ADay);

        staged.Should().ContainSingle().Which.EnrollmentId.Should().Be(confirmed.Id.Value);
    }

    /// <summary>
    /// Each occurrence of a session, is reminded on its own, a day before it starts.
    /// </summary>
    [Fact]
    public async Task EachOccurrence_IsRemindedOnItsOwn()
    {
        var (session, calendar) = Planned(30, 31, 32);
        await StoreAsync(calendar, session, Enroll(session, Moments.Now));

        var first = await StageAsync(FirstDay - ADay);
        var second = await StageAsync(FirstDay);
        var third = await StageAsync(FirstDay.AddDays(1));

        first.Should().ContainSingle().Which.StartsAt.Should().Be(FirstDay);
        second.Should().ContainSingle().Which.StartsAt.Should().Be(FirstDay.AddDays(1));
        third.Should().ContainSingle().Which.StartsAt.Should().Be(FirstDay.AddDays(2));
        new[] { first, second, third }.SelectMany(facts => facts).Select(fact => fact.TrainingOccurrenceId)
            .Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// A canceled session, is reminded of nothing.
    /// </summary>
    [Fact]
    public async Task ACanceledSession_IsRemindedOfNothing()
    {
        var (session, calendar) = Planned(30);
        var enrollment = Enroll(session, Moments.Now);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now.AddDays(1)))
            .ShouldBeSuccess();
        await StoreAsync(calendar, session, enrollment);

        (await StageAsync(FirstDay - ADay)).Should().BeEmpty();
    }

    /// <summary>
    /// An occurrence moved before its reminder, is reminded a day before its new start, and not
    /// before its old one.
    /// </summary>
    [Fact]
    public async Task AMovedOccurrence_IsRemindedOfItsNewStart()
    {
        var (session, calendar) = Planned(30);
        Move(session, calendar, toDay: 40, at: Moments.Now.AddDays(1));
        await StoreAsync(calendar, session, Enroll(session, Moments.Now));

        (await StageAsync(FirstDay - ADay)).Should().BeEmpty("the occurrence no longer starts that day");
        (await StageAsync(Moments.Now.AddDays(39))).Should().ContainSingle()
            .Which.StartsAt.Should().Be(Moments.Now.AddDays(40));
    }

    /// <summary>
    /// An occurrence moved after its reminder was staged, is reminded again, of its new start.
    /// </summary>
    [Fact]
    public async Task AnOccurrenceMovedAfterItsReminder_IsRemindedAgain()
    {
        var (session, calendar) = Planned(30);
        await StoreAsync(calendar, session, Enroll(session, Moments.Now));
        (await StageAsync(FirstDay - ADay)).Should().ContainSingle();

        await ChangeAsync(session.Id, (stored, itsCalendar) =>
            Move(stored, itsCalendar, toDay: 35, at: FirstDay - TimeSpan.FromHours(12), RescheduleReason.Unforeseen));

        (await StageAsync(FirstDay - TimeSpan.FromHours(6))).Should().BeEmpty("the new start is days away");
        (await StageAsync(Moments.Now.AddDays(34))).Should().ContainSingle()
            .Which.StartsAt.Should().Be(Moments.Now.AddDays(35));
    }

    /// <summary>
    /// A seat taken inside the lead time, is owed no reminder of that occurrence: the reminder is
    /// settled as waived, and does not come back.
    /// </summary>
    [Fact]
    public async Task ASeatTakenInsideTheLeadTime_IsWaived_AndRemindedOfTheNextDay()
    {
        var (session, calendar) = Planned(30, 32);
        var late = Enroll(session, FirstDay - TimeSpan.FromHours(3));
        await StoreAsync(calendar, session, late);

        var staged = await StageAsync(FirstDay - TimeSpan.FromHours(2));
        var settledAgain = await SettleAsync(FirstDay - TimeSpan.FromHours(1));
        var nextDay = await StageAsync(FirstDay.AddDays(1));

        staged.Should().BeEmpty("their confirmation, sent that minute, already says when and where");
        settledAgain.Should().Be(0, "a waived reminder is settled, and is not owed at every poll");
        (await LedgerAsync()).Should().ContainSingle(line => line.Waived);
        nextDay.Should().ContainSingle("a seat taken more than a day before an occurrence is reminded of it")
            .Which.StartsAt.Should().Be(FirstDay.AddDays(2));
    }

    /// <summary>
    /// An occurrence brought forward to less than a day after a seat was taken, is reminded all
    /// the same: the confirmation announced the start it had then.
    /// </summary>
    /// <remarks>
    /// The seat is taken eighteen hours before the first day, which is waived, and three weeks
    /// before the second. The second is then brought forward to the first day's afternoon.
    /// </remarks>
    [Fact]
    public async Task AnOccurrenceBroughtForwardRightAfterASeatWasTaken_IsStillReminded()
    {
        var (session, calendar) = Planned(10, 30);
        var enrolledAt = Moments.Now.AddDays(9).AddHours(6);
        var broughtForward = Moments.ScheduleIn(days: 10, hours: 4);
        await StoreAsync(calendar, session, Enroll(session, enrolledAt));

        await ChangeAsync(session.Id, (stored, itsCalendar) =>
            TrainingSessionPlanningDomainService.RescheduleOccurrence(
                    stored,
                    itsCalendar,
                    stored.Occurrences.MaxBy(occurrence => occurrence.Schedule.StartsAt)!.Id,
                    broughtForward,
                    RescheduleReason.Unforeseen,
                    UserId.Create(Guid.NewGuid()),
                    enrolledAt.AddHours(1))
                .ShouldBeSuccess());
        var staged = await StageAsync(enrolledAt.AddHours(2));

        staged.Should().ContainSingle("the seat was taken for a start three weeks away, not for this one")
            .Which.StartsAt.Should().Be(broughtForward.StartsAt);
        (await LedgerAsync()).Should().HaveCount(2).And.ContainSingle(line => line.Waived, "the first day's confirmation stands");
    }

    /// <summary>
    /// A reminder missed while no host ran, is staged late, as long as the occurrence has not
    /// started.
    /// </summary>
    /// <param name="hoursBeforeTheStart">How long before the start the host comes back.</param>
    /// <param name="expected">How many reminders are staged then.</param>
    [Theory]
    [InlineData(2, 1)]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    public async Task AReminderMissedDuringAnOutage_IsStagedLate_UntilTheOccurrenceStarts(int hoursBeforeTheStart, int expected)
    {
        var (session, calendar) = Planned(30);
        await StoreAsync(calendar, session, Enroll(session, Moments.Now));

        var staged = await StageAsync(FirstDay - TimeSpan.FromHours(hoursBeforeTheStart));

        staged.Should().HaveCount(expected);
    }

    /// <summary>
    /// A batch, settles no more than it is asked to, earliest start first.
    /// </summary>
    [Fact]
    public async Task ABatch_SettlesNoMoreThanItIsAskedTo()
    {
        var (session, calendar) = Planned(30);
        await StoreAsync(calendar, session, Enroll(session, Moments.Now), Enroll(session, Moments.Now), Enroll(session, Moments.Now));

        (await SettleAsync(FirstDay - ADay, batchSize: 2)).Should().Be(2);
        (await SettleAsync(FirstDay - ADay, batchSize: 2)).Should().Be(1);
        (await LedgerAsync()).Should().HaveCount(3);
    }

    /// <summary>
    /// Two hosts reading the same batch, stage it once: the ledger's key refuses the second save,
    /// whole, and nothing of it is written.
    /// </summary>
    [Fact]
    public async Task TwoHostsReadingTheSameBatch_StageItOnce()
    {
        var (session, calendar) = Planned(30);
        await StoreAsync(calendar, session, Enroll(session, Moments.Now), Enroll(session, Moments.Now));
        var now = FirstDay - ADay;
        await using var first = _store.OpenSession();
        await using var second = _store.OpenSession();
        var firstLedger = new OccurrenceReminderLedger(first);
        var secondLedger = new OccurrenceReminderLedger(second);
        var readByFirst = await firstLedger.GetDueAsync(now, now + ADay, 10);
        var readBySecond = await secondLedger.GetDueAsync(now, now + ADay, 10);

        foreach (var reminder in readByFirst)
        {
            firstLedger.Record(reminder, waived: false, now);
        }

        foreach (var reminder in readBySecond)
        {
            secondLedger.Record(reminder, waived: false, now);
        }

        await new SchedulingUnitOfWork(first).SaveChangesAsync();
        var lost = () => new SchedulingUnitOfWork(second).SaveChangesAsync();

        readBySecond.Should().BeEquivalentTo(readByFirst, "both hosts polled before either saved");
        await lost.Should().ThrowAsync<DbUpdateException>("the key refuses a second line for the same reminder");
        (await LedgerAsync()).Should().HaveCount(2, "one line per reminder, written by the host that saved first");
    }

    /// <summary>
    /// The lead time, is twenty-four hours on the instant, on the day the clocks change too.
    /// </summary>
    /// <remarks>
    /// The occurrence starts on Monday 27 March 2028 at 01:00 in Brussels, hours after the clocks
    /// went forward. Twenty-four hours earlier is 00:00 on Sunday by the clocks of that day, not
    /// 01:00. Written in UTC, because the SQLite store of this suite orders instants by the
    /// clock they were written with.
    /// </remarks>
    [Fact]
    public async Task TheLeadTime_IsTwentyFourHoursOnTheInstant_WhenTheClocksChange()
    {
        var start = new DateTimeOffset(2028, 3, 26, 23, 0, 0, TimeSpan.Zero);
        var (session, calendar) = PlannedAt(start);
        await StoreAsync(calendar, session, Enroll(session, Moments.Now));
        var midnightOnSundayInBrussels = new DateTimeOffset(2028, 3, 25, 23, 0, 0, TimeSpan.Zero);

        (await StageAsync(midnightOnSundayInBrussels - TimeSpan.FromMinutes(1))).Should().BeEmpty();
        (await StageAsync(midnightOnSundayInBrussels)).Should().ContainSingle().Which.StartsAt.Should().Be(start);
    }

    private static PlannedSession Planned(params int[] days)
        => PlannedAt([.. days.Select(day => Moments.Now.AddDays(day))]);

    // A published session whose enrollment stays open until its first day starts, so a seat can be
    // taken inside the lead time.
    private static PlannedSession PlannedAt(params DateTimeOffset[] starts)
    {
        var (session, calendar) = Sessions.Draft();

        foreach (var start in starts)
        {
            TrainingSessionPlanningDomainService.PlanOccurrence(
                    session,
                    calendar,
                    TrainingOccurrenceId.Generate(),
                    OccurrenceSchedule.Create(start, start.AddHours(3)).ShouldBeSuccess(),
                    Moments.Now)
                .ShouldBeSuccess();
        }

        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(12), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(
                EnrollmentPeriod.Create(Moments.Now.AddDays(-7), starts.Min()).ShouldBeSuccess(), Moments.Now)
            .ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(1).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        return new PlannedSession(session, calendar);
    }

    private static Enrollment Enroll(TrainingSession session, DateTimeOffset at)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                UserId.Create(Guid.NewGuid()),
                null,
                DeliveryChoice.Onsite,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                at)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();

    private static void Move(
        TrainingSession session,
        TrainerCalendar calendar,
        int toDay,
        DateTimeOffset at,
        RescheduleReason? reason = null)
        => TrainingSessionPlanningDomainService.RescheduleOccurrence(
                session,
                calendar,
                session.OnlyOccurrenceId(),
                Moments.ScheduleIn(toDay),
                reason ?? RescheduleReason.Planned,
                UserId.Create(Guid.NewGuid()),
                at)
            .ShouldBeSuccess();

    private async Task StoreAsync(TrainerCalendar calendar, TrainingSession session, params Enrollment[] enrollments)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        var repository = new EnrollmentRepository(context);

        foreach (var enrollment in enrollments)
        {
            repository.Add(enrollment);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task ChangeAsync(TrainingSessionId sessionId, Action<TrainingSession, TrainerCalendar> change)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var calendars = new TrainerCalendarRepository(context);
        var session = (await sessions.GetByIdAsync(sessionId))!;
        var calendar = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;

        change(session, calendar);
        sessions.Update(session);
        calendars.Update(calendar);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<IReadOnlyList<TrainingOccurrenceReminderDueIntegrationEvent>> StageAsync(DateTimeOffset now)
    {
        var publisher = new StagedFacts();

        await SettleAsync(now, publisher: publisher);

        return publisher.Facts;
    }

    private async Task<int> SettleAsync(DateTimeOffset now, int batchSize = 100, StagedFacts? publisher = null)
    {
        await using var context = _store.OpenSession();

        return await new OccurrenceReminders(
                new OccurrenceReminderLedger(context),
                publisher ?? new StagedFacts(),
                new SchedulingUnitOfWork(context),
                new FixedClock(now))
            .StageDueAsync(ADay, batchSize);
    }

    private async Task<List<OccurrenceReminder>> LedgerAsync()
    {
        await using var context = _store.OpenSession();

        return await context.OccurrenceReminders.AsNoTracking().ToListAsync();
    }

    private sealed class StagedFacts : IIntegrationEventPublisher<ISchedulingUnitOfWork>
    {
        public List<EnrollmentReconfirmationDueIntegrationEvent> Invitations { get; } = [];

        public List<TrainingOccurrenceReminderDueIntegrationEvent> Facts { get; } = [];

        public Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
        {
            if (integrationEvent is EnrollmentReconfirmationDueIntegrationEvent invitation)
            {
                Invitations.Add(invitation);
            }
            else
            {
                Facts.Add((TrainingOccurrenceReminderDueIntegrationEvent)integrationEvent);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>Both hosts can poll in the last week. Only a new first schedule warrants another invitation.</summary>
    [Fact]
    public async Task Reconfirmation_InvitesOncePerRevisionAndSuppressesObsoleteDelivery()
    {
        var (session, calendar) = Planned(30);
        var enrollment = Enroll(session, Moments.Now);
        await StoreAsync(calendar, session, enrollment);
        var now = FirstDay.AddDays(-7);
        var facts = new StagedFacts();

        (await InviteAsync(now.AddTicks(-1), facts)).Should().Be(0);
        (await InviteAsync(now, facts)).Should().Be(1);
        (await InviteAsync(now.AddDays(1), facts)).Should().Be(0);
        var first = facts.Invitations.Should().ContainSingle().Which;
        first.FirstScheduleId.Should().Be(session.FirstScheduleId.Value);
        first.EnrollmentId.Should().Be(enrollment.Id.Value);

        await using var read = _store.OpenSession();
        var query = new ReconfirmationQuery(read);
        (await query.FindAsync(first.EnrollmentId, first.FirstScheduleId, now, CancellationToken.None))!
            .ParticipantId.Should().Be(enrollment.Participant.Value);

        await ChangeAsync(session.Id, (stored, itsCalendar) => Move(stored, itsCalendar, 32, now));
        (await query.FindAsync(first.EnrollmentId, first.FirstScheduleId, now, CancellationToken.None)).Should().BeNull();
        (await InviteAsync(now, facts)).Should().Be(0);
        (await InviteAsync(now.AddDays(2), facts)).Should().Be(1);
        var second = facts.Invitations.Last();
        second.FirstScheduleId.Should().NotBe(first.FirstScheduleId);
        await ChangeAsync(session.Id, (stored, itsCalendar) => TrainingSessionPlanningDomainService.Cancel(
            stored, itsCalendar, Cancellations.ByTheTrainer(now.AddDays(3))).ShouldBeSuccess());
        (await query.FindAsync(second.EnrollmentId, second.FirstScheduleId, now.AddDays(3), CancellationToken.None))
            .Should().BeNull();
    }

    /// <summary>Confirmed participants are counted over the entire roster even when only some reply.</summary>
    [Fact]
    public async Task Reconfirmation_TenRepliesKeepTwelveSeats()
    {
        var (session, calendar) = Planned(30);
        var now = FirstDay.AddDays(-6);
        var holders = Enumerable.Range(0, 12).Select(_ => Enroll(session, now)).ToArray();
        foreach (var holder in holders.Take(10))
        {
            EnrollmentDomainService.Reconfirm(session, holder, session.FirstScheduleId, now).ShouldBeSuccess();
        }

        await StoreAsync(calendar, session, holders);
        var facts = new StagedFacts();
        (await InviteAsync(now, facts)).Should().Be(2);
        (await InviteAsync(FirstDay, facts)).Should().Be(0);
        await using var read = _store.OpenSession();
        var counts = await new EnrollmentRepository(read).CountRepliesAsync(session.Id, session.FirstScheduleId, CancellationToken.None);
        counts.Should().Be((10, 2));
        (await new TrainingSessionRepository(read).GetByIdAsync(session.Id))!.Occupancy.Total.Should().Be(12);
    }

    private async Task<int> InviteAsync(DateTimeOffset now, StagedFacts facts)
    {
        await using var context = _store.OpenSession();
        return await new ReconfirmationInvitations(new ReconfirmationQuery(context), facts,
            new SchedulingUnitOfWork(context), new FixedClock(now)).StageDueAsync(100, CancellationToken.None);
    }

    /// <summary>A reply while delivery is pending suppresses the invitation. Withdrawn holders get none.</summary>
    [Fact]
    public async Task Reconfirmation_OnlyOutstandingHoldersCanReceiveAnInvitation()
    {
        var (session, calendar) = Planned(30, 32);
        var holder = Enroll(session, Moments.Now);
        var withdrawn = Enroll(session, Moments.Now);
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now.AddDays(1)).ShouldBeSuccess();
        await StoreAsync(calendar, session, holder, withdrawn);

        var facts = new StagedFacts();
        var now = FirstDay.AddDays(-4);
        (await InviteAsync(now, facts)).Should().Be(1);
        facts.Invitations.Single().EnrollmentId.Should().Be(holder.Id.Value);

        await using (var write = _store.OpenSession())
        {
            var enrollment = (await new EnrollmentRepository(write).GetByIdAsync(holder.Id))!;
            enrollment.InviteToReconfirm(session.FirstScheduleId)
                .ShouldContainError(EnrollmentErrorCodes.ReconfirmationUnavailable);
            EnrollmentDomainService.Reconfirm(session, enrollment, session.FirstScheduleId, now).ShouldBeSuccess();
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        (await new ReconfirmationQuery(read).FindAsync(
            holder.Id.Value, session.FirstScheduleId.Value, now, CancellationToken.None)).Should().BeNull();
        (await InviteAsync(now.AddDays(1), facts)).Should().Be(0);
    }
}
