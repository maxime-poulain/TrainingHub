using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RetractParticipationBreak;

/// <summary>
/// Refuses a <see cref="RetractParticipationBreakCommand"/> that names no enrollment.
/// </summary>
public sealed class RetractParticipationBreakCommandValidator : AbstractValidator<RetractParticipationBreakCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public RetractParticipationBreakCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
