namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>
/// One participant on the attendance sheet of a day.
/// </summary>
/// <remarks>
/// A name, a seat and a mark, and nothing that reaches the account (ADR 0145). The name is the
/// account's, read when the sheet is; an account erased since has none.
/// </remarks>
public sealed class AttendanceEntryHttpResponse
{
    /// <summary>Whether this is the second confirmed absence for this enrollment.</summary>
    public bool OfferSupport { get; init; }

    /// <summary>The enrollment that holds the seat.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The participant's first name, or <see langword="null"/> when the account has none.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, or <see langword="null"/> when the account has none.</summary>
    public string? Lastname { get; init; }

    /// <summary>The seat held that day, <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string Seat { get; init; }

    /// <summary>
    /// Whether the participant belongs to another session and makes up a missed class here. They are marked
    /// like anybody else and never evaluated.
    /// </summary>
    public bool IsGuest { get; init; }

    /// <summary>The mark taken: <c>NotRecorded</c>, <c>Present</c>, <c>Late</c> or <c>Absent</c>.</summary>
    public required string Mark { get; init; }

    /// <summary>Replacements of a recorded mark, oldest first.</summary>
    public required IReadOnlyList<AttendanceCorrectionHttpResponse> Corrections { get; init; }

    /// <summary>Confidential observations, oldest first.</summary>
    public required IReadOnlyList<AttendanceObservationHttpResponse> Observations { get; init; }

    /// <summary>Whether an administrator has taken responsibility for further mark changes.</summary>
    public bool IsMarkLocked { get; init; }

    /// <summary>Verified minutes from complete evidence only. Null when none are known.</summary>
    public int? AttendedMinutes { get; init; }

    /// <summary>Time revisions without account identifiers or confidential reasons.</summary>
    public List<AttendanceTimeHttpResponse> Times { get; init; } = [];
}
