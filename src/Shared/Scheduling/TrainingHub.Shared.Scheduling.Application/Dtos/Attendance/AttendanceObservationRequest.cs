namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>Append a private observation to a marked attendance entry.</summary>
public sealed class AttendanceObservationRequest
{
    /// <summary>The observation about this participant for this occurrence.</summary>
    public string Text { get; init; } = null!;
}
