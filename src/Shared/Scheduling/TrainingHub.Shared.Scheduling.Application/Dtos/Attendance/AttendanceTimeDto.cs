namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>Observed times and attribution for one revision.</summary>
public sealed class AttendanceTimeDto
{
    /// <summary>Visits in chronological order.</summary>
    public required List<AttendanceIntervalDto> Visits { get; init; }

    /// <summary>Unknown if null.</summary>
    public List<AttendanceIntervalDto>? Breaks { get; init; }

    /// <summary>Observed end of teaching.</summary>
    public DateTimeOffset? ActualEnd { get; init; }

    /// <summary>The scheduled start when recorded.</summary>
    public required DateTimeOffset ScheduledStart { get; init; }

    /// <summary>Time of recording.</summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>Only administrators may revise an administrative correction.</summary>
    public required bool IsAdministrative { get; init; }
}

/// <summary>Arrival and departure or a break.</summary>
public sealed class AttendanceIntervalDto
{
    /// <summary>Observed start.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Observed end.</summary>
    public DateTimeOffset? Until { get; init; }
}
