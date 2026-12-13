using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;

/// <summary>
/// Refuses a <see cref="PlanTrainingOccurrenceCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Only the identifiers are a question about the message. Whether the day and the two times make
/// an occurrence is the domain's to say, and it says it with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class PlanTrainingOccurrenceCommandValidator : AbstractValidator<PlanTrainingOccurrenceCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public PlanTrainingOccurrenceCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
