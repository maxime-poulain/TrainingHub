using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.CorrectReprimand;

/// <summary>Both identifiers must be present. Scheduling owns the business rules.</summary>
public sealed class CorrectReprimandCommandValidator : AbstractValidator<CorrectReprimandCommand>
{
    /// <summary>Checks the session and enrollment identifiers.</summary>
    public CorrectReprimandCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
