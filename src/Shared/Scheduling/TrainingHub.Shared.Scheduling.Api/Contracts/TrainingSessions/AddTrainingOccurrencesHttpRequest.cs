using System.ComponentModel.DataAnnotations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>The trainer's confirmed dates and Brussels times. Order identifies an item on refusal.</summary>
public sealed class AddTrainingOccurrencesHttpRequest : IValidatableObject
{
    /// <summary>One or more explicit schedules. No recurrence is stored.</summary>
    [Required, MinLength(1), MaxLength(OccurrenceRepetition.MaximumCount)]
    public List<PlanTrainingOccurrenceHttpRequest> Occurrences { get; init; } = [];

    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        for (var index = 0; index < Occurrences.Count; index++)
        {
            if (Occurrences[index] is null)
            {
                yield return new ValidationResult("An occurrence is required.", [$"Occurrences[{index}]"]);
            }
        }
    }
}
