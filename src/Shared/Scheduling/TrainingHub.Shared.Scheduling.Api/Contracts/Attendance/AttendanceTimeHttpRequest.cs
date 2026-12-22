namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Replace the observed times for one participant at a reviewed revision.</summary>
public sealed class AttendanceTimeHttpRequest
{
    /// <summary>Number of revisions already reviewed.</summary>
    public required int ExpectedRevision { get; init; }

    /// <summary>Observed visits with independently optional endpoints.</summary>
    public required List<AttendanceIntervalHttpRequest> Visits { get; init; }

    /// <summary>Null if unknown, empty if confirmed uninterrupted.</summary>
    public List<AttendanceIntervalHttpRequest>? Breaks { get; init; }

    /// <summary>Actual end of instruction if observed.</summary>
    public DateTimeOffset? ActualEnd { get; init; }
}

/// <summary>One observed interval.</summary>
public sealed class AttendanceIntervalHttpRequest
{
    /// <summary>Arrival or start of break.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Departure or end of break.</summary>
    public DateTimeOffset? Until { get; init; }
}

/// <summary>Administrative correction with a confidential reason.</summary>
public sealed class CorrectAttendanceTimeHttpRequest
{
    /// <summary>Replacement observations.</summary>
    public required AttendanceTimeHttpRequest Time { get; init; }

    /// <summary>Confidential reason.</summary>
    public required string Reason { get; init; }
}
