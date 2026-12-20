using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Append a private observation to a marked attendance entry.</summary>
public sealed class RecordAttendanceObservationHttpRequest
{
    /// <summary>The observation about this participant on this day.</summary>
    [Required]
    public string Text { get; init; } = null!;
}
