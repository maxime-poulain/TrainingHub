using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Discard;

/// <summary>
/// Refuses a <see cref="DiscardTrainingSessionCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// Whether the session is a draft is the domain's to say, with its own code (ADR 0016, ADR 0046).
/// </remarks>
public sealed class DiscardTrainingSessionCommandValidator : AbstractValidator<DiscardTrainingSessionCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public DiscardTrainingSessionCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
