using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;

/// <summary>
/// Refuses a <see cref="WithdrawEnrollmentCommand"/> whose identifier is empty.
/// </summary>
public sealed class WithdrawEnrollmentCommandValidator : AbstractValidator<WithdrawEnrollmentCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public WithdrawEnrollmentCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
