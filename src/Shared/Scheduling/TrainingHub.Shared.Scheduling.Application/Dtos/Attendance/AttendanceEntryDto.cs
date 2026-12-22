namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>
/// One participant on the attendance sheet of an occurrence, as the trainer who takes it reads it.
/// </summary>
/// <remarks>
/// The name is read from the participant's account when the sheet is asked for, never stored with
/// the sheet, and absent for an account that stated none (ADR 0126).
/// </remarks>
public sealed class AttendanceEntryDto
{
    /// <summary>Whether this is the second confirmed absence for this enrollment.</summary>
    public bool OfferSupport { get; init; }

    /// <summary>The enrollment that holds the seat.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The participant's first name, or <see langword="null"/>.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, or <see langword="null"/>.</summary>
    public string? Lastname { get; init; }

    /// <summary>The seat held for that occurrence, <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string Seat { get; init; }

    /// <summary>Whether the participant belongs to another session and makes up a missed class here (ADR 0200).</summary>
    public bool IsGuest { get; init; }

    /// <summary>The mark taken: <c>NotRecorded</c>, <c>Present</c>, <c>Late</c> or <c>Absent</c>.</summary>
    public required string Mark { get; init; }

    /// <summary>Replacements of a recorded mark, oldest first.</summary>
    public required IReadOnlyList<AttendanceCorrectionDto> Corrections { get; init; }

    /// <summary>Confidential observations, oldest first.</summary>
    public required IReadOnlyList<AttendanceObservationDto> Observations { get; init; }

    /// <summary>Whether an administrator has taken responsibility for further mark changes.</summary>
    public bool IsMarkLocked { get; init; }

    /// <summary>Verified minutes from complete evidence only. Null when none are known.</summary>
    public int? AttendedMinutes { get; init; }

    /// <summary>Time revisions without account identifiers or confidential reasons.</summary>
    public List<AttendanceTimeDto> Times { get; init; } = [];
}
