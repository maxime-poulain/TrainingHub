using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ExcludeEnrollment;

/// <summary>Both identifiers must be present. Scheduling owns the business rules.</summary>
public sealed class ExcludeEnrollmentCommandValidator : AbstractValidator<ExcludeEnrollmentCommand>
{
    /// <summary>Checks the session and enrollment identifiers.</summary>
    public ExcludeEnrollmentCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
