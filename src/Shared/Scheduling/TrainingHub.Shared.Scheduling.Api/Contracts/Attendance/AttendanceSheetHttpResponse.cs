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

    /// <summary>Whoever held a seat that day, with the mark of each.</summary>
    public required IReadOnlyList<AttendanceEntryHttpResponse> Entries { get; init; }

    /// <summary>What became of the day, or <see langword="null"/> while nobody has said.</summary>
    public DayOutcomeHttpResponse? Outcome { get; init; }
}
