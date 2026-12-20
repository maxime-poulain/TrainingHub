using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Answer;

/// <summary>Require identifiers before loading a session.</summary>
public sealed class AnswerTrainerReplacementCommandValidator : AbstractValidator<AnswerTrainerReplacementCommand>
{
    /// <summary>Reject empty identifiers.</summary>
    public AnswerTrainerReplacementCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.InvitationId).NotEmpty();
    }
}
