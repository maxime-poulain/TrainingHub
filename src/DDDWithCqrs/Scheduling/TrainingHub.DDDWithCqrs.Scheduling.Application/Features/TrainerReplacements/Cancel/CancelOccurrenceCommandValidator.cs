using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Cancel;

/// <summary>Require the class, the start the organizer confirmed and a cause.</summary>
public sealed class CancelOccurrenceCommandValidator : AbstractValidator<CancelOccurrenceCommand>
{
    /// <summary>Reject an unidentified class. Which causes exist is the domain's to say.</summary>
    public CancelOccurrenceCommandValidator()
    {
        RuleFor(command => command.Cancellation.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Cancellation.OccurrenceId).NotEmpty();
        RuleFor(command => command.Cancellation.ExpectedStart).NotEmpty();
        RuleFor(command => command.Cancellation.Cause).NotEmpty();
    }
}
