using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>Delivery evidence determines the amount due at cancellation and completion (ADR 0182).</summary>
public sealed class RefundEntitlementTests
{
    private static readonly Price Hundred = Price.Create(100m, 0).ShouldBeSuccess();

    /// <summary>A three-hour day followed by a canceled ninety minutes leaves a third due.</summary>
    [Fact]
    public void Cancellation_WeightsByDurationAndRoundsTheFinalCentUp()
    {
        var days = Days(180, 90);
        var end = days[0].Schedule.EndsAt;
        var refund = Canceled(Hundred, end, [(days[0], OccurrenceOutcome.Given(end)), (days[1], null)]);

        refund.AmountDue.Should().Be(33.34m);
        refund.IsFull.Should().BeFalse();
        refund.IsPending.Should().BeFalse();
    }

    /// <summary>Two days out of three give a single rounded share, never two rounded thirds.</summary>
    [Fact]
    public void Completion_RefundsOnlyTeachingNotMadeUp()
    {
        var days = Days(180, 180, 180);
        var refund = Completed(Hundred, [(days[0], NotGiven(days[0])),
            (days[1], OccurrenceOutcome.Given(days[1].Schedule.EndsAt)), (days[2], NotGiven(days[2]))]);

        refund.AmountDue.Should().Be(66.67m);
        refund.IsFull.Should().BeFalse();
        refund.IsPending.Should().BeFalse();
    }

    /// <summary>Half of the frozen EUR 12.71 including VAT rounds to EUR 6.36.</summary>
    [Fact]
    public void AnExistingPresumptionCountsAsDeliveryRegardlessOfPersonalAttendance()
    {
        var days = Days(180, 180);
        var presumed = OccurrenceOutcome.PresumedGiven(days[0].Schedule.EndsAt.AddDays(7));

        Completed(Price.Create(10.50m, 21).ShouldBeSuccess(), [(days[0], presumed), (days[1], NotGiven(days[1]))])
            .AmountDue.Should().Be(6.36m);
        var delivered = Completed(Hundred, [(days[0], presumed), (days[1], OccurrenceOutcome.Given(days[1].Schedule.EndsAt))]);
        delivered.AmountDue.Should().BeNull();
        delivered.IsPending.Should().BeFalse();
    }

    /// <summary>An interrupted sitting or an old missing outcome carries no inferred duration.</summary>
    [Fact]
    public void AnUnprovenDurationLeavesTheEntireAmountPending()
    {
        var days = Days(180, 180);
        var interruptedAt = days[1].FirstStart.AddMinutes(83);
        var interrupted = OccurrenceOutcome.Interrupted(interruptedAt);
        var missing = Canceled(Hundred, interruptedAt.AddDays(30), [(days[0], null), (days[1], NotGiven(days[1]))]);
        var cutShort = Canceled(Hundred, interruptedAt, [(days[0], NotGiven(days[0])), (days[1], interrupted)]);

        foreach (var decision in new[] { missing, cutShort, Completed(Hundred, [(days[0], null)]), Completed(Hundred, []) })
        {
            decision.AmountDue.Should().BeNull();
            decision.IsFull.Should().BeFalse();
            decision.IsPending.Should().BeTrue();
        }
    }

    /// <summary>
    /// FIN-02. Whatever the evidence says or lacks, nothing is owed for a free session, so its amount
    /// is known at once. A free session given in full still raises no question of a refund.
    /// </summary>
    [Fact]
    public void AFreeSessionNeverAwaitsEvidence()
    {
        var free = Price.Create(0m, 21).ShouldBeSuccess();
        var days = Days(180, 180);
        var interruptedAt = days[1].FirstStart.AddMinutes(83);
        var missing = Canceled(free, interruptedAt.AddDays(30), [(days[0], null), (days[1], NotGiven(days[1]))]);
        var cutShort = Canceled(free, interruptedAt,
            [(days[0], NotGiven(days[0])), (days[1], OccurrenceOutcome.Interrupted(interruptedAt))]);

        foreach (var decision in new[] { missing, cutShort, Completed(free, [(days[0], null)]), Completed(free, []) })
        {
            decision.IsPending.Should().BeFalse();
            decision.AmountDue.Should().Be(0m);
            decision.IsFull.Should().BeTrue();
        }

        Completed(free, [(days[0], OccurrenceOutcome.Given(days[0].Schedule.EndsAt))]).AmountDue.Should().BeNull();
    }

    /// <summary>A missed replacement cannot prove zero hours before a move made during teaching.</summary>
    [Fact]
    public void ReschedulingPreservesTheShareAndTheEarlierStart()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.FirstStart).ToArray();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, days[0].Id,
            Moments.ScheduleIn(40), RescheduleReason.Unforeseen, Cancellations.Trainer,
            days[0].FirstStart.AddMinutes(30)).ShouldBeSuccess();

        Completed(Hundred, [(days[0], NotGiven(days[0])), (days[1], NotGiven(days[1]))])
            .IsPending.Should().BeTrue();
        var madeUp = OccurrenceOutcome.Given(days[0].Schedule.EndsAt);
        Completed(Hundred, [(days[0], madeUp), (days[1], NotGiven(days[1]))]).AmountDue.Should().Be(50m);
    }

    /// <summary>A declaration excludes breaks. Extra teaching cannot pay for a later day that was lost.</summary>
    [Theory]
    [InlineData(0, 10000)]
    [InlineData(60, 8334)]
    [InlineData(180, 5000)]
    [InlineData(200, 5000)]
    public void InterruptionCountsOnlyDeclaredTeachingMinutes(int minutes, int expectedCents)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.FirstStart).ToArray();
        var at = days[0].FirstStart.AddMinutes(83);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(at)).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(session, days[0].Id, [], at).ShouldBeSuccess();
        sheet.DeclareTaughtMinutes(session, Evaluations.Minutes(minutes), Cancellations.Trainer, at.AddDays(1)).ShouldBeSuccess();

        var refund = Canceled(Hundred, at, [(days[0], sheet.Outcome), (days[1], null)]);

        refund.AmountDue.Should().Be(expectedCents / 100m);
        refund.IsPending.Should().BeFalse();
        refund.IsFull.Should().Be(minutes == 0);
    }

    /// <summary>The participant can dispute a seven-day presumption without erasing the original verdict.</summary>
    [Fact]
    public void CorrectingAPresumption_ChangesTheRefundWithoutChangingTheOutcome()
    {
        var (session, _) = Sessions.Published();
        var day = session.Occurrences.Single();
        var at = day.Schedule.EndsAt.AddDays(7);
        var sheet = AttendanceSheet.OpenToPresume(session, day.Id, [], at).ShouldBeSuccess();
        sheet.PresumeGiven(at).ShouldBeSuccess();
        Completed(Hundred, [(day, sheet.Outcome)]).AmountDue.Should().BeNull();

        var reason = AttendanceCorrectionReason.Create("The trainer confirmed a shorter lesson.").ShouldBeSuccess();
        sheet.CorrectTaughtMinutesByAdministrator(null, Evaluations.Minutes(120), reason, UserId.Generate(), at.AddHours(1)).ShouldBeSuccess();

        Completed(Hundred, [(day, sheet.Outcome)]).AmountDue.Should().Be(33.34m);
        sheet.Outcome!.Kind.Should().Be(OccurrenceOutcome.PresumedGivenName);
        sheet.Outcome.RecordedAt.Should().Be(at);
    }

    /// <summary>Catalog withdrawal alone creates no entitlement. A lost day after removal is still refundable.</summary>
    [Fact]
    public void AWithdrawalOnlyAffectsTheRefundWhenTeachingIsLost()
    {
        var days = Days(180, 90);
        var end = days[0].Schedule.EndsAt;
        var given = OccurrenceOutcome.Given(end);
        var active = EnrollmentStatus.Confirmed.RefundDue(Hundred, null, TrainingSessionStatus.Published, null,
            [(days[0], given), (days[1], null)]).ShouldBeSuccess();
        active.AmountDue.Should().BeNull();
        active.IsPending.Should().BeFalse();

        foreach (var cause in new[] { CancellationCause.TrainerWithdrawn, CancellationCause.TrainingWithdrawn })
        {
            var cancellation = SessionCancellation.ByTheSystem(cause, end);
            var refund = EnrollmentStatus.Canceled.RefundDue(Hundred, end, TrainingSessionStatus.Canceled, cancellation,
                [(days[0], given), (days[1], null)]).ShouldBeSuccess();

            refund.AmountDue.Should().Be(33.34m);
            refund.IsPending.Should().BeFalse();
        }
    }

    /// <summary>Rounding a partial amount to the whole price does not make it an integral refund.</summary>
    [Fact]
    public void OneCentAndFreeSessionsRemainDistinctFromAnUnknownAmount()
    {
        var days = Days(180, 180);
        var partial = Completed(Price.Create(0.01m, 0).ShouldBeSuccess(),
            [(days[0], OccurrenceOutcome.Given(days[0].Schedule.EndsAt)), (days[1], NotGiven(days[1]))]);
        partial.AmountDue.Should().Be(0.01m);
        partial.IsFull.Should().BeFalse();

        var free = Completed(Price.Create(0m, 0).ShouldBeSuccess(), [(days[0], NotGiven(days[0]))]);
        free.AmountDue.Should().Be(0m);
        free.IsPending.Should().BeFalse();
        free.IsFull.Should().BeTrue();
    }

    /// <summary>Earlier withdrawals and refusals do not acquire a second claim on completion.</summary>
    [Fact]
    public void CompletionOnlyIncludesConfirmedParticipants()
    {
        var day = Days(90).Single();
        foreach (var status in new[] { EnrollmentStatus.Refused, EnrollmentStatus.Withdrawn, EnrollmentStatus.Canceled })
        {
            var decision = status.RefundDue(Hundred, null, TrainingSessionStatus.Completed, null,
                [(day, NotGiven(day))]).ShouldBeSuccess();
            decision.IsPending.Should().BeFalse();
            decision.AmountDue.Should().BeNull();
        }

        var full = Completed(Hundred, [(day, NotGiven(day))]);
        full.IsFull.Should().BeTrue();
        full.AmountDue.Should().Be(100m);
    }

    private static RefundEntitlement Canceled(Price price, DateTimeOffset at,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> days)
        => EnrollmentStatus.Canceled.RefundDue(price, at, TrainingSessionStatus.Canceled,
            Cancellations.ByTheTrainer(at), days).ShouldBeSuccess();

    private static RefundEntitlement Completed(Price price,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> days)
        => EnrollmentStatus.Confirmed.RefundDue(price, null, TrainingSessionStatus.Completed, null, days).ShouldBeSuccess();

    private static OccurrenceOutcome NotGiven(TrainingOccurrence day)
        => OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, day.Schedule.EndsAt);

    private static TrainingOccurrence[] Days(params int[] minutes)
    {
        var (session, calendar) = Sessions.Draft();
        for (var index = 0; index < minutes.Length; index++)
        {
            var start = Moments.Now.AddDays(30 + index);
            var schedule = OccurrenceSchedule.Create(start, start.AddMinutes(minutes[index])).ShouldBeSuccess();
            TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), schedule, Moments.Now).ShouldBeSuccess();
        }

        return [.. session.Occurrences.OrderBy(day => day.FirstStart)];
    }
}
