using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>PUT /TrainingSession/{trainingSessionId}/occurrences/{trainingOccurrenceId}</c>:
/// when the occurrence takes place instead.
/// </summary>
/// <remarks>
/// A day and two times of day in Brussels, as when the occurrence was planned; nullable so a
/// missing one is refused by <c>[Required]</c> rather than read as midnight on the first day of
/// year one.
/// </remarks>
public sealed class ChangeTrainingOccurrenceScheduleHttpRequest
{
    /// <summary>The day the occurrence takes place, in Brussels.</summary>
    [Required]
    public DateOnly? Day { get; init; }

    /// <summary>The time of day the occurrence starts, in Brussels.</summary>
    [Required]
    public TimeOnly? StartsAt { get; init; }

    /// <summary>The time of day the occurrence ends, in Brussels.</summary>
    [Required]
    public TimeOnly? EndsAt { get; init; }
}
