using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RemoveOccurrence;

/// <summary>
/// Refuses a <see cref="RemoveTrainingOccurrenceCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Whether the occurrence may go is the domain's to say, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class RemoveTrainingOccurrenceCommandValidator : AbstractValidator<RemoveTrainingOccurrenceCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public RemoveTrainingOccurrenceCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
