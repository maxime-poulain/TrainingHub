using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>Proration uses teaching time alone and rounds up only at the end (FIN-24).</summary>
public sealed class ExclusionRefundTests
{
    private static readonly DateTimeOffset Start = Moments.Now.AddDays(30);

    /// <summary>All five agreed examples for three six-hour occurrences, with gaps between days.</summary>
    [Theory]
    [InlineData(0, 0, 900)]
    [InlineData(0, 150, 775)]
    [InlineData(0, 360, 600)]
    [InlineData(0, 900, 600)]
    [InlineData(1, 180, 450)]
    [InlineData(2, 180, 150)]
    public void Exclusion_UsesOnlyTeachingTime(int day, int minutes, int due)
    {
        var days = Schedule(0, 24, 48);
        var decision = Start.AddDays(day).AddMinutes(minutes);
        var occurrences = days.Select(item => (item, item.Schedule.EndsAt <= decision
            ? OccurrenceOutcome.Given(item.Schedule.EndsAt) : null)).ToArray();

        EnrollmentStatus.Excluded.RefundDueOnExclusion(Price.Create(900m, 0).ShouldBeSuccess(), decision, occurrences)
            .ShouldBeSuccess().Should().Be(due);
    }

    /// <summary>The one-hour lunch break contributes nothing to the 3.5 hours consumed.</summary>
    [Fact]
    public void Exclusion_AcrossLunch_IgnoresTheBreak()
    {
        var (session, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, TrainingOccurrenceId.Generate(),
            Moments.ScheduleIn(30, 4), Moments.Now).ShouldBeSuccess();
        var days = session.Occurrences.OrderBy(day => day.FirstStart).ToArray();

        EnrollmentStatus.Excluded.RefundDueOnExclusion(Price.Create(600m, 0).ShouldBeSuccess(), Start.AddMinutes(270),
                [(days[0], OccurrenceOutcome.Given(days[0].Schedule.EndsAt)), (days[1], null)])
            .ShouldBeSuccess().Should().Be(250m);
    }

    /// <summary>Any fractional cent rounds up and a whole cent remains unchanged.</summary>
    [Fact]
    public void Exclusion_RoundsUpOnceIncludingVat()
    {
        var first = Sessions.Published().Session.Occurrences.Single();
        decimal? Refund(decimal price, int vat = 0)
            => EnrollmentStatus.Excluded.RefundDueOnExclusion(Price.Create(price, vat).ShouldBeSuccess(),
                Start.AddHours(2), [(first, null)]).ShouldBeSuccess();

        Refund(100m).Should().Be(33.34m);
        Refund(99.99m).Should().Be(33.33m);
        Refund(100m, 21).Should().Be(40.34m);
        Refund(0m).Should().Be(0m);
    }

    /// <summary>Unknown delivery stays pending until an attested outcome is available.</summary>
    [Fact]
    public void MissingOutcome_IsPendingUntilTheDurationIsEstablished()
    {
        var days = Schedule(0, 24);
        var end = days[0].Schedule.EndsAt;
        decimal? Refund(OccurrenceOutcome? outcome)
            => EnrollmentStatus.Excluded.RefundDueOnExclusion(Price.Create(900m, 0).ShouldBeSuccess(),
                end.AddMinutes(5), [(days[0], outcome), (days[1], null)]).ShouldBeSuccess();

        Refund(null).Should().BeNull();
        Refund(OccurrenceOutcome.Interrupted(end.AddMinutes(-60))).Should().BeNull();
        Refund(OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, end)).Should().Be(900m);
        Refund(OccurrenceOutcome.Given(end)).Should().Be(450m);
        Refund(OccurrenceOutcome.PresumedGiven(end.AddDays(7))).Should().Be(450m);
        var taught = TeachingRecord.Create(Evaluations.Minutes(150), UserId.Generate(), end).ShouldBeSuccess();
        Refund(OccurrenceOutcome.Create(OccurrenceOutcome.InterruptedName, end, null, null, [taught])
            .ShouldBeSuccess()).Should().Be(712.50m);
    }

    /// <summary>
    /// FIN-02. A free session owes nothing on exclusion, even before its evidence arrives. Zero does
    /// not say the converse: a paid session delivered in full before the decision also leaves zero.
    /// </summary>
    [Fact]
    public void AFreeSession_NeverAwaitsEvidence_AndZeroAloneDoesNotMeanFree()
    {
        var day = Schedule(0)[0];
        var end = day.Schedule.EndsAt;
        decimal? Refund(decimal price, OccurrenceOutcome? outcome)
            => EnrollmentStatus.Excluded.RefundDueOnExclusion(Price.Create(price, 21).ShouldBeSuccess(),
                end.AddMinutes(5), [(day, outcome)]).ShouldBeSuccess();

        Refund(0m, null).Should().Be(0m);
        Refund(0m, OccurrenceOutcome.Interrupted(end.AddMinutes(-60))).Should().Be(0m);
        Refund(900m, null).Should().BeNull();
        Refund(900m, OccurrenceOutcome.Given(end)).Should().Be(0m);
        EnrollmentStatus.Confirmed.RefundDueOnExclusion(Price.Create(0m, 0).ShouldBeSuccess(), end, [(day, null)])
            .ShouldBeSuccess().Should().BeNull("nobody was excluded");
    }

    /// <summary>An interrupted sitting has no proven duration. A later move cannot rewrite the original decision.</summary>
    [Fact]
    public void MoveAfterTheStart_DoesNotDoubleChargeTheParticipant()
    {
        var (session, calendar) = Sessions.Published();
        var first = session.Occurrences.Single();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, first.Id, Moments.ScheduleIn(40),
            RescheduleReason.Unforeseen, Cancellations.Trainer, Start.AddMinutes(60)).ShouldBeSuccess();

        var price = Price.Create(300m, 0).ShouldBeSuccess();
        EnrollmentStatus.Excluded.RefundDueOnExclusion(price, Start.AddMinutes(30), [(first, null)])
            .ShouldBeSuccess().Should().Be(250m);
        var missed = OccurrenceOutcome.NotGiven(NotGivenCause.Other, null, first.Schedule.EndsAt);
        EnrollmentStatus.Excluded.RefundDueOnExclusion(price, Start.AddMinutes(30), [(first, missed)])
            .ShouldBeSuccess().Should().Be(250m);
        var taught = TeachingRecord.Create(Evaluations.Minutes(45), UserId.Generate(), first.Schedule.EndsAt).ShouldBeSuccess();
        var attested = OccurrenceOutcome.Create(OccurrenceOutcome.NotGivenName, first.Schedule.EndsAt,
            NotGivenCause.Other, null, [taught]).ShouldBeSuccess();
        EnrollmentStatus.Excluded.RefundDueOnExclusion(price, Start.AddDays(1), [(first, attested)])
            .ShouldBeSuccess().Should().Be(225m);
        EnrollmentStatus.Excluded.RefundDueOnExclusion(price, Start.AddDays(1), [(first, null)])
            .ShouldBeSuccess().Should().BeNull();
    }

    /// <summary>One declaration cannot split instruction across the exclusion instant.</summary>
    [Fact]
    public void InterruptedReplacement_OnlyChargesMinutesKnownToPrecedeExclusion()
    {
        var (session, calendar) = Sessions.Published();
        var day = session.Occurrences.Single();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id, Moments.ScheduleIn(40),
            RescheduleReason.Unforeseen, Cancellations.Trainer, Start.AddMinutes(30)).ShouldBeSuccess();

        var price = Price.Create(300m, 0).ShouldBeSuccess();
        var replacement = day.Schedule.StartsAt;
        var between = Start.AddDays(1);
        decimal? Refund(DateTimeOffset decision, DateTimeOffset interruption, int minutes)
        {
            var record = TeachingRecord.Create(Evaluations.Minutes(minutes), UserId.Generate(), interruption.AddMinutes(5)).ShouldBeSuccess();
            var outcome = OccurrenceOutcome.Create(OccurrenceOutcome.InterruptedName, interruption, null, null, [record])
                .ShouldBeSuccess();
            return EnrollmentStatus.Excluded.RefundDueOnExclusion(price, decision, [(day, outcome)]).ShouldBeSuccess();
        }

        Refund(between, replacement.AddHours(2), 120).Should().BeNull();
        Refund(replacement.AddMinutes(30), replacement.AddHours(2), 120).Should().BeNull();
        Refund(between, replacement.AddHours(2), 0).Should().Be(300m);
        Refund(between, replacement.AddHours(-1), 30).Should().Be(250m);
        Refund(replacement.AddHours(4), replacement.AddHours(2), 120).Should().Be(100m);
    }

    /// <summary>A move at the exact start leaves no time consumed before the replacement begins.</summary>
    [Fact]
    public void MoveAtTheFirstStart_CannotRefundMoreThanTheAgreedPrice()
    {
        var (session, calendar) = Sessions.Published();
        var first = session.Occurrences.Single();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, first.Id, Moments.ScheduleIn(40),
            RescheduleReason.Unforeseen, Cancellations.Trainer, Start).ShouldBeSuccess();

        EnrollmentStatus.Excluded.RefundDueOnExclusion(Prices.Standard, Start.AddDays(1), [(first, null)])
            .ShouldBeSuccess().Should().Be(Prices.Standard.AmountIncludingVat);
    }

    private static TrainingOccurrence[] Schedule(params int[] offsets)
    {
        var (session, calendar) = Sessions.Draft();
        foreach (var hours in offsets)
        {
            var start = Start.AddHours(hours);
            var schedule = OccurrenceSchedule.Create(start, start.AddHours(6)).ShouldBeSuccess();
            TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, TrainingOccurrenceId.Generate(),
                schedule, Moments.Now).ShouldBeSuccess();
        }

        return [.. session.Occurrences.OrderBy(day => day.FirstStart)];
    }
}
