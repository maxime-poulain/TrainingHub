using FluentValidation;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.AddOccurrences;

/// <summary>Checks the session identity and shape of the submitted selection.</summary>
public sealed class AddTrainingOccurrencesCommandValidator : AbstractValidator<AddTrainingOccurrencesCommand>
{
    /// <summary>Leaves local time and date decisions to Scheduling.</summary>
    public AddTrainingOccurrencesCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Selection).Must(selection =>
            selection?.Occurrences is { Count: > 0 and <= OccurrenceRepetition.MaximumCount } items
            && items.All(item => item is not null));
    }
}
