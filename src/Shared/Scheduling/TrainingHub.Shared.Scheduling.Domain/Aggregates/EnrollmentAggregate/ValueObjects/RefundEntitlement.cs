using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// What the participant is owed for teaching not delivered. Missing evidence leaves the
/// amount pending, except for a free session, whose zero is known without it (FIN-02). A known zero
/// means a free session. No payment is made (ADR 0182).
/// </summary>
public sealed class RefundEntitlement : ValueObject
{
    /// <summary>No entitlement follows from the session's delivery.</summary>
    private static readonly RefundEntitlement None = new(null, isPending: false, isFull: false);

    /// <summary>The participant may be owed a refund, but the amount is not yet known.</summary>
    private static readonly RefundEntitlement Pending = new(null, isPending: true, isFull: false);

    /// <summary>The session was free: whatever was not delivered, nothing is owed for it.</summary>
    private static readonly RefundEntitlement Free = new(0m, isPending: false, isFull: true);

    /// <summary>The amount in euros including VAT, when established.</summary>
    public decimal? AmountDue { get; }

    /// <summary>Whether the decision is awaiting evidence.</summary>
    public bool IsPending { get; }

    /// <summary>Whether the whole price is due, independently of rounding.</summary>
    public bool IsFull { get; }

    private RefundEntitlement(decimal? amountDue, bool isPending, bool isFull)
    {
        AmountDue = amountDue;
        IsPending = isPending;
        IsFull = isFull;
    }

    /// <summary>
    /// Weights each occurrence once by its scheduled duration. A move preserves that duration.
    /// Round only the final share of the agreed VAT-inclusive price, up to the next cent.
    /// </summary>
    /// <param name="enrollmentStatus">The status of the seat under consideration.</param>
    /// <param name="agreedPrice">The price agreed at confirmation.</param>
    /// <param name="canceledAt">The enrollment's cancellation instant, if any.</param>
    /// <param name="sessionStatus">The session's status.</param>
    /// <param name="cancellation">The session's cancellation, if any.</param>
    /// <param name="occurrences">Every occurrence and its recorded outcome, if any.</param>
    /// <param name="lost">What this participant lost apart from those outcomes, if anything.</param>
    /// <returns>The decision for this enrollment at cancellation or completion.</returns>
    public static Result<RefundEntitlement> Create(
        EnrollmentStatus enrollmentStatus,
        Price agreedPrice,
        DateTimeOffset? canceledAt,
        TrainingSessionStatus sessionStatus,
        SessionCancellation? cancellation,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> occurrences,
        LostTeaching? lost = null)
    {
        ArgumentNullException.ThrowIfNull(enrollmentStatus);
        ArgumentNullException.ThrowIfNull(agreedPrice);
        ArgumentNullException.ThrowIfNull(sessionStatus);
        ArgumentNullException.ThrowIfNull(occurrences);

        var completed = enrollmentStatus == EnrollmentStatus.Confirmed && sessionStatus == TrainingSessionStatus.Completed &&
            cancellation is null && canceledAt is null;
        var canceled = enrollmentStatus == EnrollmentStatus.Canceled && sessionStatus == TrainingSessionStatus.Canceled &&
            cancellation is not null && canceledAt == cancellation.CanceledAt;
        if (!completed && !canceled)
        {
            return Result<RefundEntitlement>.Success(None);
        }

        var unproven = agreedPrice.IsFree ? Free : Pending;
        var missed = lost ?? LostTeaching.None;
        decimal totalTicks = missed.Canceled.Ticks;
        decimal deliveredTicks = 0;
        foreach (var (occurrence, outcome) in occurrences)
        {
            var delivered = missed.Declined(occurrence.Id) ? TimeSpan.Zero : DeliveredDuration(occurrence, outcome, canceledAt);
            if (delivered is null)
            {
                return Result<RefundEntitlement>.Success(unproven);
            }

            totalTicks += occurrence.Schedule.Duration.Ticks;
            deliveredTicks += delivered.Value.Ticks;
        }

        if (totalTicks == 0)
        {
            return Result<RefundEntitlement>.Success(unproven);
        }

        if (deliveredTicks == totalTicks)
        {
            return Result<RefundEntitlement>.Success(None);
        }

        if (agreedPrice.IsFree)
        {
            return Result<RefundEntitlement>.Success(Free);
        }

        var cents = decimal.Ceiling(agreedPrice.AmountIncludingVat * 100m * (totalTicks - deliveredTicks) / totalTicks);
        return Result<RefundEntitlement>.Success(
            new RefundEntitlement(cents / 100m, isPending: false, isFull: deliveredTicks == 0));
    }

    private static TimeSpan? DeliveredDuration(
        TrainingOccurrence occurrence, OccurrenceOutcome? outcome, DateTimeOffset? canceledAt)
    {
        // An open search prevents teaching, including after the original slot was missed.
        if (outcome is null && (occurrence.NeedsReplacement || occurrence.FirstStart > canceledAt))
        {
            return TimeSpan.Zero;
        }

        // An interruption or a disputed presumption can have later evidence. Count only minutes
        // taught, cap them per occurrence and never infer delivery from the cancellation clock.
        if (outcome?.TaughtMinutes is { } minutes)
        {
            return TimeSpan.FromTicks(Math.Min(minutes * TimeSpan.TicksPerMinute, occurrence.Schedule.Duration.Ticks));
        }

        if (occurrence.Schedule.EndsAt > canceledAt)
        {
            return null;
        }

        // A full replacement counts once. A missed replacement cannot prove how much
        // teaching took place before the move (ATT-23).
        return outcome?.Kind switch
        {
            OccurrenceOutcome.GivenName or OccurrenceOutcome.PresumedGivenName => occurrence.Schedule.Duration,
            OccurrenceOutcome.NotGivenName when occurrence.InterruptedStart is null => TimeSpan.Zero,
            _ => null
        };
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return AmountDue;
        yield return IsPending;
        yield return IsFull;
    }
}
