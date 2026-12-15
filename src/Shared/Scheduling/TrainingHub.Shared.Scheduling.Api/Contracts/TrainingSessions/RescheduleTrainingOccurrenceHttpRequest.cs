using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>POST /TrainingSession/{trainingSessionId}/occurrences/{trainingOccurrenceId}/reschedule</c>.
/// </summary>
/// <remarks>
/// The new day and hours in Brussels, why the occurrence moves, and what the trainer wants to add.
/// </remarks>
public sealed class RescheduleTrainingOccurrenceHttpRequest
{
    /// <summary>The day the occurrence moves to, in Brussels.</summary>
    [Required]
    public DateOnly? Day { get; init; }

    /// <summary>The time of day it starts, in Brussels.</summary>
    [Required]
    public TimeOnly? StartsAt { get; init; }

    /// <summary>The time of day it ends, in Brussels; the duration does not change.</summary>
    [Required]
    public TimeOnly? EndsAt { get; init; }

    /// <summary>
    /// Why it moves: <c>Planned</c>, recorded at least 48 hours ahead, or <c>Unforeseen</c>.
    /// </summary>
    [Required]
    public string Reason { get; init; } = null!;

    /// <summary>What the trainer wants to add, at most 500 characters. Confidential.</summary>
    public string? Note { get; init; }
}
