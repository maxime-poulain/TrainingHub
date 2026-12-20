using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetSessionEvaluations;

/// <summary>
/// Refuses a <see cref="GetEvaluationsByTrainingSessionIdQuery"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// The handler returns no register for a missing or unowned session (ADR 0122).
/// </remarks>
public sealed class GetEvaluationsByTrainingSessionIdQueryValidator : AbstractValidator<GetEvaluationsByTrainingSessionIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetEvaluationsByTrainingSessionIdQueryValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
