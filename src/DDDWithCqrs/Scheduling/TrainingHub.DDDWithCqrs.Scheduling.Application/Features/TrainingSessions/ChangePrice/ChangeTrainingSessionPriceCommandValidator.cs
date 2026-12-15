using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangePrice;

/// <summary>
/// Refuses a <see cref="ChangeTrainingSessionPriceCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// The identifier is the only question about the message. Whether the amount and the rate make a
/// price is the domain's to say, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class ChangeTrainingSessionPriceCommandValidator : AbstractValidator<ChangeTrainingSessionPriceCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ChangeTrainingSessionPriceCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
