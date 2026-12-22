namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>Replace the observed times for one participant at a reviewed revision.</summary>
public sealed class AttendanceTimeRequest
{
    /// <summary>Number of revisions already reviewed.</summary>
    public required int ExpectedRevision { get; init; }

    /// <summary>Observed visits with independently optional endpoints.</summary>
    public required List<AttendanceIntervalRequest> Visits { get; init; }

    /// <summary>Null if unknown, empty if confirmed uninterrupted.</summary>
    public List<AttendanceIntervalRequest>? Breaks { get; init; }

    /// <summary>Actual end of instruction if observed.</summary>
    public DateTimeOffset? ActualEnd { get; init; }
}

/// <summary>One observed interval.</summary>
public sealed class AttendanceIntervalRequest
{
    /// <summary>Arrival or start of break.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Departure or end of break.</summary>
    public DateTimeOffset? Until { get; init; }
}

/// <summary>Administrative correction with a confidential reason.</summary>
public sealed class CorrectAttendanceTimeRequest
{
    /// <summary>Replacement observations.</summary>
    public required AttendanceTimeRequest Time { get; init; }

    /// <summary>Confidential reason.</summary>
    public required string Reason { get; init; }
}
