using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;

/// <summary>
/// Refuses a <see cref="PublishTrainingSessionCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// The identifier is the only question about the message. Whether the session is ready to be
/// published is the domain's to say, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class PublishTrainingSessionCommandValidator : AbstractValidator<PublishTrainingSessionCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public PublishTrainingSessionCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
