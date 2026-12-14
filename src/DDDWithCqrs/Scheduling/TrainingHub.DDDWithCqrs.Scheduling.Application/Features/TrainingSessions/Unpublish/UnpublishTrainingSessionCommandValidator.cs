using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Unpublish;

/// <summary>
/// Refuses a <see cref="UnpublishTrainingSessionCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// The identifier is the only question about the message. Whether the session may go back to a
/// draft is the domain's to say, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class UnpublishTrainingSessionCommandValidator : AbstractValidator<UnpublishTrainingSessionCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public UnpublishTrainingSessionCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
