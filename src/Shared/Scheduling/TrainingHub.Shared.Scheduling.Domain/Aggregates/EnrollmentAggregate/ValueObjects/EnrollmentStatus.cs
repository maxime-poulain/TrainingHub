using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Where an enrollment stands: holding a seat, withdrawn by the participant, refused by the trainer
/// or canceled with the session.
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

    /// <summary>
    /// The status's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private EnrollmentStatus(string name)
    {
        Name = name;
    }

    private static readonly EnrollmentStatus[] All = [Confirmed, Withdrawn, Canceled, Refused];

    /// <summary>
    /// A confirmed enrollment is active until the last occurrence ends, even between occurrences.
    /// Completion may be recorded later. Neither confirmation nor activity proves attendance.
    /// </summary>
    /// <param name="sessionStatus">The session's current status.</param>
    /// <param name="lastEnd">The latest scheduled end, or null when there are no occurrences.</param>
    /// <param name="now">The instant of the read.</param>
    /// <returns>Whether the participant still has an active enrollment.</returns>
    public bool IsActiveAt(TrainingSessionStatus sessionStatus, DateTimeOffset? lastEnd, DateTimeOffset now)
        => this == Confirmed && sessionStatus == TrainingSessionStatus.Published && now < lastEnd;

    /// <summary>
    /// Determines the full refund owed when no occurrence was delivered (FIN-07, FIN-10, FIN-11).
    /// Attendance marks have no bearing on delivery.
    /// </summary>
    /// <param name="agreedPrice">The price frozen on this enrollment.</param>
    /// <param name="canceledAt">When the enrollment was canceled with its session.</param>
    /// <param name="sessionStatus">The session's status.</param>
    /// <param name="cancellation">The session's cancellation, if recorded.</param>
    /// <param name="occurrences">Every occurrence and its recorded outcome, if any.</param>
    /// <returns>The agreed price, or null when a full refund cannot be established.</returns>
    public Result<Price?> FullRefundDueOnCancellation(
        Price agreedPrice,
        DateTimeOffset? canceledAt,
        TrainingSessionStatus sessionStatus,
        SessionCancellation? cancellation,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> occurrences)
        => RefundDue(agreedPrice, canceledAt, sessionStatus, cancellation, occurrences)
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
    /// <returns>The entitlement, including whether evidence is still missing.</returns>
    public Result<RefundEntitlement> RefundDue(
        Price agreedPrice,
        DateTimeOffset? canceledAt,
        TrainingSessionStatus sessionStatus,
        SessionCancellation? cancellation,
        IReadOnlyCollection<(TrainingOccurrence Occurrence, OccurrenceOutcome? Outcome)> occurrences)
        => RefundEntitlement.Create(this, agreedPrice, canceledAt, sessionStatus, cancellation, occurrences);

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
