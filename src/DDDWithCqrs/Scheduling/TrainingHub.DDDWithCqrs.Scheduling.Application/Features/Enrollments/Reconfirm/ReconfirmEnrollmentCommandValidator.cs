using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Reconfirm;

/// <summary>
/// Refuses a <see cref="ReconfirmEnrollmentCommand"/> whose identifier is empty.
/// </summary>
public sealed class ReconfirmEnrollmentCommandValidator : AbstractValidator<ReconfirmEnrollmentCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ReconfirmEnrollmentCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
        RuleFor(command => command.FirstScheduleId).NotEmpty();
    }
}
