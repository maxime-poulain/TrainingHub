using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RefuseEnrollment;

/// <summary>Both identifiers must be present. Scheduling owns the motive rules.</summary>
public sealed class RefuseEnrollmentCommandValidator : AbstractValidator<RefuseEnrollmentCommand>
{
    /// <summary>Checks the session and enrollment identifiers.</summary>
    public RefuseEnrollmentCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
