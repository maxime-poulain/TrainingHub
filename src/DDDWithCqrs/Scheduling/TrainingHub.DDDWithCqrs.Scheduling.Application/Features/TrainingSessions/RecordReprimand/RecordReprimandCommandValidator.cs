using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordReprimand;

/// <summary>Both identifiers must be present. Scheduling owns the business rules.</summary>
public sealed class RecordReprimandCommandValidator : AbstractValidator<RecordReprimandCommand>
{
    /// <summary>Checks the session and enrollment identifiers.</summary>
    public RecordReprimandCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
