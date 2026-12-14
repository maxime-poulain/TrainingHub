using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;

/// <summary>
/// Refuses a <see cref="GetTrainingSessionByIdQuery"/> whose identifier is empty.
/// </summary>
public sealed class GetTrainingSessionByIdQueryValidator : AbstractValidator<GetTrainingSessionByIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetTrainingSessionByIdQueryValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
    }
}
