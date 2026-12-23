using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.TakeBack;

/// <summary>Require the session, the class and the time the trainer was shown.</summary>
public sealed class TakeBackAbsenceCommandValidator : AbstractValidator<TakeBackAbsenceCommand>
{
    /// <summary>Reject an unidentified class.</summary>
    public TakeBackAbsenceCommandValidator()
    {
        RuleFor(command => command.Class.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Class.OccurrenceId).NotEmpty();
        RuleFor(command => command.Class.ExpectedStart).NotEmpty();
    }
}
