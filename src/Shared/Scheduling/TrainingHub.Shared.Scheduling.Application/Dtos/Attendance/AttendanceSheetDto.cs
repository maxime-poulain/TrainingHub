namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>
/// The attendance sheet of one occurrence of a session, as its trainer reads it (ADR 0145).
/// </summary>
public sealed class AttendanceSheetDto
{
    /// <summary>The session.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence the sheet is about.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>When the occurrence starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When the occurrence ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Whoever was expected at that occurrence, with the mark of each.</summary>
    public required IReadOnlyList<AttendanceEntryDto> Entries { get; init; }

    /// <summary>Whoever keeps a seat for that occurrence and misses it by agreement, without a mark (ADR 0199).</summary>
    public IReadOnlyList<ParticipantOnBreakDto> OnBreak { get; init; } = [];

    /// <summary>What became of the occurrence, or <see langword="null"/> while nobody has said.</summary>
    public OccurrenceOutcomeDto? Outcome { get; init; }

    /// <summary>Whether the occurrence currently accepts marks and observations from an active trainer.</summary>
    public required bool CanRecord { get; init; }

    /// <summary>Exclusive deadline on the current schedule.</summary>
    public required DateTimeOffset RecordingClosesAt { get; init; }
}
