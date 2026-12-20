namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>A private observation, independent of any grade.</summary>
public sealed class AttendanceObservationHttpResponse
{
    /// <summary>What the trainer observed.</summary>
    public required string Text { get; init; }

    /// <summary>When it was written.</summary>
    public required DateTimeOffset RecordedAt { get; init; }
}
