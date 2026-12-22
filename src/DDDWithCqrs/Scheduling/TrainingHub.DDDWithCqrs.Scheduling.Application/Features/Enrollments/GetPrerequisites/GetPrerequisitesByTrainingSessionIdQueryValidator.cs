using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetPrerequisites;

/// <summary>
/// Refuses a <see cref="GetPrerequisitesByTrainingSessionIdQuery"/> whose identifier is empty.
/// </summary>
public sealed class GetPrerequisitesByTrainingSessionIdQueryValidator : AbstractValidator<GetPrerequisitesByTrainingSessionIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetPrerequisitesByTrainingSessionIdQueryValidator()
    {
        RuleFor(query => query.TrainingSessionId).NotEmpty();
    }
}
