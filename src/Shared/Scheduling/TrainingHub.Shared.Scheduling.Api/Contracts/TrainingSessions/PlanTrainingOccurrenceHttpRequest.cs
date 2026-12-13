using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>POST /TrainingSession/{trainingSessionId}/occurrences</c>.
/// </summary>
/// <remarks>
/// A day and two times of day, read in Brussels local time, because that is how a trainer says
/// when a training takes place. The caller sends no offset and no time zone: the trainings are
/// delivered in Belgium, and the domain is what turns the three values into instants — and what
/// refuses a time the clocks skip or repeat on the night they move.
/// <para>
/// The three are nullable so that a missing one is refused by <c>[Required]</c> rather than
/// silently read as midnight on the first day of year one.
/// </para>
/// </remarks>
public sealed class PlanTrainingOccurrenceHttpRequest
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
