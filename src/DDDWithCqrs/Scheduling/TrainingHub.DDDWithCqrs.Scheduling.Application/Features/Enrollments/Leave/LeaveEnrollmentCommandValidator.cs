using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Leave;

/// <summary>
/// Refuses a <see cref="LeaveEnrollmentCommand"/> whose identifier is empty.
/// </summary>
public sealed class LeaveEnrollmentCommandValidator : AbstractValidator<LeaveEnrollmentCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public LeaveEnrollmentCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
