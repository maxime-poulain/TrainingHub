namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// What the layered application service accepts to enroll the caller in a session.
/// </summary>
/// <remarks>
/// No participant: a member enrolls themselves, read from the caller. No price either: the
/// enrollment agrees to the session's own, frozen at the moment it is made (ADR 0127).
/// </remarks>
public sealed class EnrollmentRequest
{
    /// <summary>The session to follow.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The caller's enrollment to replace atomically, only for a confirmed transfer.</summary>
    public Guid? TransferFromEnrollmentId { get; init; }

    /// <summary>The destination terms reviewed by the participant, required for transfers only.</summary>
    public string? ReviewedOffer { get; init; }

    /// <summary>
    /// Whether the caller was told that a transfer keeps the refund of a later withdrawal. When it no
    /// longer does, the transfer is refused and the seat kept (ADR 0227). Read for transfers only.
    /// </summary>
    public bool RefundExpected { get; init; }

    /// <summary>The kind of seat asked for: <c>Onsite</c> or <c>Remote</c>.</summary>
    public string Seat { get; init; } = null!;

    /// <summary>Echo the private reference only after accepting the displayed travel warning.</summary>
    public string? TravelAcknowledgment { get; init; }

    /// <summary>
    /// The reference of the prerequisites the participant read and confirmed, required when the
    /// training states any (ADR 0203).
    /// </summary>
    public string? PrerequisitesReference { get; init; }
}
