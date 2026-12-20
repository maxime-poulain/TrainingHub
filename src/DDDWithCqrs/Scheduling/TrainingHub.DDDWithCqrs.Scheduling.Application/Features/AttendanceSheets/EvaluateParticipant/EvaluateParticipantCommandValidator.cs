using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.EvaluateParticipant;

/// <summary>
/// Refuses a <see cref="EvaluateParticipantCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// The domain checks the grade, comment and conduct (ADR 0043).
/// </remarks>
public sealed class EvaluateParticipantCommandValidator : AbstractValidator<EvaluateParticipantCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public EvaluateParticipantCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
