using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;

/// <summary>
/// Refuses a <see cref="CreateTrainingSessionCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// The HTTP contract refuses an empty training identifier already, and this validator does not
/// assume it did: it answers anything that reaches a dispatcher (ADR 0046).
/// </remarks>
public sealed class CreateTrainingSessionCommandValidator : AbstractValidator<CreateTrainingSessionCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public CreateTrainingSessionCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingId).NotEmpty();
    }
}
