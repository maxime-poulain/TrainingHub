using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;

/// <summary>
/// Refuses a <see cref="CancelTrainingSessionCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// The identifier is the only question about the message. Which causes a trainer may name, and
/// what a note may say, are the domain's to answer with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class CancelTrainingSessionCommandValidator : AbstractValidator<CancelTrainingSessionCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public CancelTrainingSessionCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
