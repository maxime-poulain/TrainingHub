using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;

/// <summary>
/// Refuses a <see cref="ChangeTrainingSessionMinimumParticipantsCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// Only the identifier is a question about the message. Whether the number is a threshold the session can hold is the domain's to say, and it says
/// it with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class ChangeTrainingSessionMinimumParticipantsCommandValidator : AbstractValidator<ChangeTrainingSessionMinimumParticipantsCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ChangeTrainingSessionMinimumParticipantsCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
