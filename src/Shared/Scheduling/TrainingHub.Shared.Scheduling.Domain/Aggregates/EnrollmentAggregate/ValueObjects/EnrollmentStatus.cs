using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Where an enrollment stands: holding a seat, withdrawn by the participant, refused by the trainer,
/// left voluntarily during teaching, excluded after the start or canceled with the session.
/// </summary>
/// <remarks>
/// A class rather than an <see langword="enum"/>, like <c>TrainingSessionStatus</c>. Waiting for a
/// payment arrives with the change that moves an enrollment there (ADR 0127); being canceled with
/// the session arrived with the cancellation reaching the enrollments (ADR 0135). A withdrawn or a
/// canceled enrollment is never active again; joining anew is a new enrollment. A refusal rules out joining that session again.
/// </remarks>
public sealed class EnrollmentStatus : ValueObject
{
    /// <summary>
    /// The participant secured a seat. Confirmation survives completion and says nothing about attendance.
    /// </summary>
    public static readonly EnrollmentStatus Confirmed = new("Confirmed");

    /// <summary>
    /// The participant gave the seat back, before the session began. Final.
    /// </summary>
    public static readonly EnrollmentStatus Withdrawn = new("Withdrawn");

    /// <summary>The participant permanently left after instruction began.</summary>
    public static readonly EnrollmentStatus Left = new("Left");

    /// <summary>
    /// The session was canceled while the participant held a seat in it, so the enrollment ended
    /// with it. Final. Kept apart from <see cref="Withdrawn"/>, which is the participant's own
    /// choice, because what is owed to them depends on which one it was.
    /// </summary>
    public static readonly EnrollmentStatus Canceled = new("Canceled");

    /// <summary>
    /// The trainer refused the participant before the first occurrence began. Final.
    /// </summary>
    public static readonly EnrollmentStatus Refused = new("Refused");

    /// <summary>The participant was excluded after instruction began.</summary>
    public static readonly EnrollmentStatus Excluded = new("Excluded");

    /// <summary>
    /// The status's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private EnrollmentStatus(string name)
    {
        Name = name;
    }

    private static readonly EnrollmentStatus[] All = [Confirmed, Withdrawn, Canceled, Refused, Excluded, Left];

    /// <summary>Leaving is possible from the first actual start while teaching remains.</summary>
    public Result CheckDeparture(TrainingSessionStatus sessionStatus, bool hasBegun, bool teachingRemains)
    {
        if (this != Confirmed)
        {
            return Enrollment.NotActive();
        }

        if (sessionStatus != TrainingSessionStatus.Published || !hasBegun)
        {
            return Result.Failure(EnrollmentErrorCodes.SessionNotStarted, "The session has not started yet.");
        }

        return teachingRemains
            ? Result.Success()
            : Result.Failure(EnrollmentErrorCodes.SessionOver, "This session is over. You can no longer leave it.");
    }

    /// <summary>
    /// A confirmed enrollment is active until the last scheduled occurrence ends, even between
    /// occurrences. Completion may be recorded later. Neither confirmation nor activity proves attendance.
    /// </summary>
    /// <param name="sessionStatus">The session's current status.</param>
    /// <param name="lastScheduledEnd">
    /// The latest end still scheduled, or null when no occurrence has one. The former slot of an
    /// occurrence awaiting a new date is none (ADR 0186).
    /// </param>
    /// <param name="now">The instant of the read.</param>
    /// <returns>Whether the participant still has an active enrollment.</returns>
    public bool IsActiveAt(TrainingSessionStatus sessionStatus, DateTimeOffset? lastScheduledEnd, DateTimeOffset now)
        => this == Confirmed && sessionStatus == TrainingSessionStatus.Published && now < lastScheduledEnd;

    /// <summary>
    /// A confirmed enrollment awaits new dates while its published session has nothing scheduled
    /// ahead and an occurrence still to be given a date. The seat is held and nothing can be
    /// joined, so this is neither activity nor the end of the session (ADR 0186).
    /// </summary>
    /// <param name="sessionStatus">The session's current status.</param>
    /// <param name="lastScheduledEnd">The latest end still scheduled, or null when no occurrence has one.</param>
    /// <param name="anOccurrenceAwaitsANewDate">Whether an occurrence was postponed without a new date.</param>
    /// <param name="now">The instant of the read.</param>
    /// <returns>Whether the participant holds a seat with nothing left to attend until a date is set.</returns>
    public bool AwaitsNewDatesAt(
        TrainingSessionStatus sessionStatus, DateTimeOffset? lastScheduledEnd, bool anOccurrenceAwaitsANewDate, DateTimeOffset now)
        => this == Confirmed && sessionStatus == TrainingSessionStatus.Published
           && anOccurrenceAwaitsANewDate && !IsActiveAt(sessionStatus, lastScheduledEnd, now);

    /// <summary>
    /// Determines the full refund owed when no occurrence was delivered (FIN-07, FIN-10, FIN-11).
    /// Attendance marks have no bearing on delivery.
    /// </summary>
    /// <param name="agreedPrice">The price frozen on this enrollment.</param>
    /// <param name="canceledAt">When the enrollment was canceled with its session.</param>
    /// <param name="sessionStatus">The session's status.</param>
    /// <param name="cancellation">The session's cancellation, if recorded.</param>
    /// <param name="occurrences">Every occurrence and its recorded outcome, if any.</param>
    /// <param name="lost">What this participant lost apart from those outcomes, if anything.</param>
    /// <returns>The agreed price, or null when a full refund cannot be established.</returns>
    public Result<Price?> FullRefundDueOnCancellation(
        Price agreedPrice,
        DateTimeOffset? canceledAt,
        TrainingSessionStatus sessionStatus,
        SessionCancellation? cancellation,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> occurrences,
        LostTeaching? lost = null)
        => RefundDue(agreedPrice, canceledAt, sessionStatus, cancellation, occurrences, lost)
            .Bind(refund => Result<Price?>.Success<Price?>(
                this == Canceled && refund.IsFull ? agreedPrice : null));

    /// <summary>
    /// Determines what the participant is owed for undelivered teaching at cancellation or
    /// completion. A refusal has its own entitlement. A withdrawal gives none (FIN-12 to FIN-14).
    /// </summary>
    /// <param name="agreedPrice">The price frozen on this enrollment.</param>
    /// <param name="canceledAt">The instant this enrollment ended with its session, if it did.</param>
    /// <param name="sessionStatus">The session's status.</param>
    /// <param name="cancellation">The session's cancellation, if recorded.</param>
    /// <param name="occurrences">Every occurrence and its recorded outcome, if any.</param>
    /// <param name="lost">What this participant lost apart from those outcomes, if anything.</param>
    /// <returns>The entitlement, including whether evidence is still missing.</returns>
    public Result<RefundEntitlement> RefundDue(
        Price agreedPrice,
        DateTimeOffset? canceledAt,
        TrainingSessionStatus sessionStatus,
        SessionCancellation? cancellation,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> occurrences,
        LostTeaching? lost = null)
        => RefundEntitlement.Create(this, agreedPrice, canceledAt, sessionStatus, cancellation, occurrences, lost);

    /// <summary>
    /// Apply FIN-24 to the agreed amount including VAT. An unknown duration leaves the entitlement
    /// pending. Attendance, the exclusion reason and intervals between occurrences never enter the calculation.
    /// What the participant had lost before counts in the price and is never consumed. A free session
    /// owes zero without any evidence (FIN-02). Zero alone does not mean free: a paid session delivered
    /// in full before the decision leaves zero as well.
    /// </summary>
    public Result<decimal?> RefundDueOnExclusion(Price agreedPrice, DateTimeOffset? excludedAt,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> occurrences,
        LostTeaching? lost = null)
    {
        ArgumentNullException.ThrowIfNull(agreedPrice);
        ArgumentNullException.ThrowIfNull(occurrences);

        if (this != Excluded || excludedAt is not { } decision)
        {
            return Result<decimal?>.Success<decimal?>(null);
        }

        if (agreedPrice.IsFree)
        {
            return Result<decimal?>.Success<decimal?>(0m);
        }

        if (occurrences.Count == 0)
        {
            return Result<decimal?>.Success<decimal?>(null);
        }

        var missed = lost ?? LostTeaching.None;
        decimal total = missed.Canceled.Ticks;
        decimal consumed = 0;
        foreach (var (occurrence, outcome) in occurrences)
        {
            total += occurrence.Schedule.Duration.Ticks;
            if (missed.Declined(occurrence.Id))
            {
                continue;
            }

            if (DeliveredTicks(occurrence, outcome, decision) is not { } ticks)
            {
                return Result<decimal?>.Success<decimal?>(null);
            }

            consumed += ticks;
        }

        // Work in ticks and cents throughout. Round up once, only when a fraction remains.
        var cents = agreedPrice.AmountIncludingVat * 100m;
        return Result<decimal?>.Success<decimal?>(decimal.Ceiling(cents * (total - consumed) / total) / 100m);
    }

    // A total spanning a move cannot distinguish the two sittings. A missed replacement
    // or an interruption before its start leaves only the original sitting to account for.
    private static bool AllTeachingPrecedesDecision(
        OccurrenceSchedule schedule, OccurrenceOutcome outcome, DateTimeOffset decision)
        => decision >= schedule.EndsAt || outcome.Kind == OccurrenceOutcome.NotGivenName
            || (outcome.Kind == OccurrenceOutcome.InterruptedName
                && (outcome.RecordedAt <= schedule.StartsAt || outcome.RecordedAt <= decision));

    private static long? DeliveredTicks(TrainingOccurrence occurrence, OccurrenceOutcome? outcome, DateTimeOffset decision)
    {
        if (decision <= occurrence.FirstStart || (occurrence.NeedsReplacement && outcome is null))
        {
            return 0;
        }

        // A decision during an original sitting uses that sitting's schedule, even if the
        // replacement is later marked not given. Only evidence about that sitting counts.
        var schedule = occurrence.Schedule;
        var previouslyInterrupted = false;
        foreach (var move in occurrence.Reschedules)
        {
            if (move.RescheduledAt >= decision)
            {
                schedule = move.PreviousSchedule;
                if (outcome?.TaughtMinutes is null)
                {
                    outcome = null;
                }

                break;
            }

            previouslyInterrupted |= move.PostponedAt is null && move.RescheduledAt > move.PreviousSchedule.StartsAt;
        }

        // A declaration can cover the interrupted sitting before a missed replacement.
        // Its duration, including a correction of a presumption, supersedes the verdict.
        if (outcome?.TaughtMinutes is { } minutes)
        {
            if (previouslyInterrupted && minutes > 0 && !AllTeachingPrecedesDecision(schedule, outcome, decision))
            {
                return null;
            }

            var limit = previouslyInterrupted ? schedule.Duration.Ticks
                : Math.Clamp((decision - schedule.StartsAt).Ticks, 0, schedule.Duration.Ticks);
            return Math.Min(limit, minutes * TimeSpan.TicksPerMinute);
        }

        if (previouslyInterrupted)
        {
            // A full replacement completed before exclusion covers the share once.
            return decision >= schedule.EndsAt && outcome?.SaysTheOccurrenceWasGiven == true
                ? schedule.Duration.Ticks
                : null;
        }

        if (decision <= schedule.StartsAt || outcome?.Kind == OccurrenceOutcome.NotGivenName)
        {
            return 0;
        }

        if (outcome?.Kind == OccurrenceOutcome.InterruptedName && outcome.RecordedAt <= decision)
        {
            return null;
        }

        if (decision < schedule.EndsAt)
        {
            return (decision - schedule.StartsAt).Ticks;
        }

        return outcome?.SaysTheOccurrenceWasGiven == true ? schedule.Duration.Ticks : null;
    }

    /// <summary>
    /// Resolves a status from the exact name stored for it.
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The status that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No status answers to the name: the row was changed outside the application.</exception>
    public static EnrollmentStatus FromName(string name)
        => Array.Find(All, status => status.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No enrollment status answers to that name.");

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <summary>
    /// Returns the status's name.
    /// </summary>
    public override string ToString() => Name;
}
