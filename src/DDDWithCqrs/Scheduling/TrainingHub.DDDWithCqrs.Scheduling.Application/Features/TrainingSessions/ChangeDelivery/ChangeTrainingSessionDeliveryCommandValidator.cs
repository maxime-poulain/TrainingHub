using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;

/// <summary>
/// Refuses a <see cref="ChangeTrainingSessionDeliveryCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// Only the identifier is a question about the message. Whether the parts make a delivery is the domain's to say, and it says
/// it with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class ChangeTrainingSessionDeliveryCommandValidator : AbstractValidator<ChangeTrainingSessionDeliveryCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ChangeTrainingSessionDeliveryCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
