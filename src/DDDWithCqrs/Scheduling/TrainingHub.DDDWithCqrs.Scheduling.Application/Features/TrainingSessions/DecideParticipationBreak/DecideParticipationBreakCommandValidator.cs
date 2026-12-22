using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.DecideParticipationBreak;

/// <summary>
/// Refuses a <see cref="DecideParticipationBreakCommand"/> that names no session or no enrollment.
/// </summary>
public sealed class DecideParticipationBreakCommandValidator : AbstractValidator<DecideParticipationBreakCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public DecideParticipationBreakCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
