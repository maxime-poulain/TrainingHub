using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Postpone;

/// <summary>Require the session, occurrence and time the organizer confirmed.</summary>
public sealed class PostponeOccurrenceCommandValidator : AbstractValidator<PostponeOccurrenceCommand>
{
    /// <summary>Reject an unidentified appointment.</summary>
    public PostponeOccurrenceCommandValidator()
    {
        RuleFor(command => command.Appointment.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Appointment.OccurrenceId).NotEmpty();
        RuleFor(command => command.Appointment.ExpectedStart).NotEmpty();
    }
}
