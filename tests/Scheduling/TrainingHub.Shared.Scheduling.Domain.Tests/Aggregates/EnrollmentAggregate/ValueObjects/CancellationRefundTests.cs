using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>Full refunds require evidence that no occurrence was delivered (FIN-11).</summary>
public sealed class CancellationRefundTests
{
    private static readonly TrainingOccurrence First = Sessions.Published().Session.Occurrences.Single();
    private static readonly DateTimeOffset Start = First.FirstStart;
    private static readonly DateTimeOffset End = First.Schedule.EndsAt;

    /// <summary>The participant is owed the agreed price including VAT until the first start.</summary>
    [Fact]
    public void BeforeTheFirstStart_TheFullAgreedPriceIsDue()
    {
        var agreed = Price.Create(10.50m, 21).ShouldBeSuccess();
        var cancellation = Cancellations.ByTheTrainer(Start.AddTicks(-1));

        var result = EnrollmentStatus.Canceled.FullRefundDueOnCancellation(
            agreed, cancellation.CanceledAt, TrainingSessionStatus.Canceled, cancellation, [(First, null)]);

        result.ShouldBeSuccess().Should().BeSameAs(agreed);
        result.ShouldBeSuccess()!.AmountIncludingVat.Should().Be(12.71m);
        Refund(SessionCancellation.ByTheSystem(CancellationCause.BelowMinimum, Moments.Now)).Should().Be(Prices.Standard);
    }

    /// <summary>Only a seat ended with the session can be refunded through its cancellation.</summary>
    [Fact]
    public void MissingOrUnrelatedCancellation_LeavesTheAmountUnknown()
    {
        var cancellation = Cancellations.ByTheTrainer(Moments.Now);
        foreach (var other in new[] { EnrollmentStatus.Confirmed, EnrollmentStatus.Withdrawn, EnrollmentStatus.Refused })
        {
            other.FullRefundDueOnCancellation(Prices.Standard, Moments.Now, TrainingSessionStatus.Canceled,
                cancellation, [(First, null)]).ShouldBeSuccess().Should().BeNull();
        }

        EnrollmentStatus.Canceled.FullRefundDueOnCancellation(Prices.Standard, Moments.Now, TrainingSessionStatus.Published,
            cancellation, [(First, null)]).ShouldBeSuccess().Should().BeNull();
        EnrollmentStatus.Canceled.FullRefundDueOnCancellation(Prices.Standard, Moments.Now, TrainingSessionStatus.Canceled,
            null, [(First, null)]).ShouldBeSuccess().Should().BeNull();
        EnrollmentStatus.Canceled.FullRefundDueOnCancellation(Prices.Standard, null, TrainingSessionStatus.Canceled,
            cancellation, [(First, null)]).ShouldBeSuccess().Should().BeNull();
        EnrollmentStatus.Canceled.FullRefundDueOnCancellation(Prices.Standard, Moments.Now, TrainingSessionStatus.Canceled,
            cancellation, []).ShouldBeSuccess().Should().BeNull();
    }

    /// <summary>Neither interruption nor the lack of a verdict proves that no teaching took place.</summary>
    [Fact]
    public void FromTheFirstStart_OnlyNotGivenEstablishesNonDelivery()
    {
        Refund(Cancellations.ByTheTrainer(Start)).Should().BeNull();
        Refund(Cancellations.ByTheTrainer(Start.AddTicks(1)), OccurrenceOutcome.Interrupted(Start.AddTicks(1))).Should().BeNull();
        Refund(Cancellations.ByTheTrainer(End.AddTicks(-1))).Should().BeNull();

        var cancellation = Cancellations.ByTheTrainer(End);
        Refund(cancellation).Should().BeNull();
        Refund(cancellation, OccurrenceOutcome.Interrupted(Start)).Should().BeNull();
        Refund(cancellation, OccurrenceOutcome.Given(End)).Should().BeNull();
        Refund(cancellation, OccurrenceOutcome.PresumedGiven(End.AddDays(7))).Should().BeNull();
        Refund(cancellation, OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, End.AddHours(1))).Should().Be(Prices.Standard);
    }

    /// <summary>A single delivered occurrence rules out a full refund across the entire session.</summary>
    [Fact]
    public void EveryStartedOccurrenceNeedsItsOwnNotGivenOutcome()
    {
        var days = Sessions.PublishedOverTwoDays().Session.Occurrences.OrderBy(day => day.FirstStart).ToArray();
        var at = days[1].Schedule.EndsAt;
        var cancellation = Cancellations.ByTheTrainer(at);
        var notGiven = OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, at);

        foreach (var other in new[] { null, OccurrenceOutcome.Given(at), OccurrenceOutcome.PresumedGiven(at.AddDays(7)) })
        {
            EnrollmentStatus.Canceled.FullRefundDueOnCancellation(Prices.Standard, at, TrainingSessionStatus.Canceled,
                cancellation, [(days[0], notGiven), (days[1], other)]).ShouldBeSuccess().Should().BeNull();
        }
    }

    /// <summary>A sitting moved while under way has already begun, even before its replacement.</summary>
    [Fact]
    public void CancellationBeforeAReplacement_DoesNotEraseTheEarlierStart()
    {
        var (session, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
            Moments.ScheduleIn(40), RescheduleReason.Unforeseen, Cancellations.Trainer, Start.AddMinutes(10)).ShouldBeSuccess();
        var at = Start.AddDays(1);

        var result = EnrollmentStatus.Canceled.FullRefundDueOnCancellation(
            Prices.Standard, at, TrainingSessionStatus.Canceled, Cancellations.ByTheTrainer(at),
            [(session.Occurrences.Single(), null)]);

        result.ShouldBeSuccess().Should().BeNull();
    }

    /// <summary>A cancellation triggered by withdrawal follows the same delivery evidence.</summary>
    [Fact]
    public void WithdrawalCausingCancellation_UsesTheSameEvidence()
    {
        Refund(SessionCancellation.ByTheSystem(CancellationCause.TrainerWithdrawn, Moments.Now)).Should().Be(Prices.Standard);
        Refund(SessionCancellation.ByTheSystem(CancellationCause.TrainingWithdrawn, End),
            OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, End)).Should().Be(Prices.Standard);
    }

    private static Price? Refund(SessionCancellation cancellation, OccurrenceOutcome? outcome = null)
        => EnrollmentStatus.Canceled.FullRefundDueOnCancellation(Prices.Standard, cancellation.CanceledAt,
            TrainingSessionStatus.Canceled, cancellation, [(First, outcome)]).ShouldBeSuccess();
}
