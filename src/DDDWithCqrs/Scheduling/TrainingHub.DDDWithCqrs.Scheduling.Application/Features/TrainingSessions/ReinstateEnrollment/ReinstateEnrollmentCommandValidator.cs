using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ReinstateEnrollment;

/// <summary>Both identifiers must be present. Scheduling owns the business rules.</summary>
public sealed class ReinstateEnrollmentCommandValidator : AbstractValidator<ReinstateEnrollmentCommand>
{
    /// <summary>Checks the session and enrollment identifiers.</summary>
    public ReinstateEnrollmentCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
