using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ReturnFromParticipationBreak;

/// <summary>
/// Refuses a <see cref="ReturnFromParticipationBreakCommand"/> that names no enrollment.
/// </summary>
public sealed class ReturnFromParticipationBreakCommandValidator : AbstractValidator<ReturnFromParticipationBreakCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ReturnFromParticipationBreakCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
