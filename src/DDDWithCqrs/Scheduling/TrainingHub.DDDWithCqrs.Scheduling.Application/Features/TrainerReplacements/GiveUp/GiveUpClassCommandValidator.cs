using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GiveUp;

/// <summary>Require the session, the class and the time the colleague was shown.</summary>
public sealed class GiveUpClassCommandValidator : AbstractValidator<GiveUpClassCommand>
{
    /// <summary>Reject an unidentified class.</summary>
    public GiveUpClassCommandValidator()
    {
        RuleFor(command => command.Class.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Class.OccurrenceId).NotEmpty();
        RuleFor(command => command.Class.ExpectedStart).NotEmpty();
    }
}
