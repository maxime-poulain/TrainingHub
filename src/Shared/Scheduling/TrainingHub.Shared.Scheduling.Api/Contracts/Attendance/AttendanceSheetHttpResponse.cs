namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>
/// The attendance sheet of one day of a session, as its trainer reads it (ADR 0145).
/// </summary>
public sealed class AttendanceSheetHttpResponse
{
    /// <summary>The session.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence the sheet is about.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>When the occurrence starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When the occurrence ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Whoever was expected that day, with the mark of each.</summary>
    public required IReadOnlyList<AttendanceEntryHttpResponse> Entries { get; init; }

    /// <summary>
    /// Whoever keeps a seat that day and misses it during an approved break. They have no entry and
    /// no mark, neither present nor absent.
    /// </summary>
    public required IReadOnlyList<ParticipantOnBreakHttpResponse> OnBreak { get; init; }

    /// <summary>What became of the day, or <see langword="null"/> while nobody has said.</summary>
    public DayOutcomeHttpResponse? Outcome { get; init; }

    /// <summary>Whether the day currently accepts marks and observations from an active trainer.</summary>
    public required bool CanRecord { get; init; }

    /// <summary>Exclusive deadline on the current schedule.</summary>
    public required DateTimeOffset RecordingClosesAt { get; init; }
}
