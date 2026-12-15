using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetByTrainingId;

/// <summary>
/// Refuses a <see cref="GetTrainingSessionsByTrainingIdQuery"/> whose training is empty.
/// </summary>
public sealed class GetTrainingSessionsByTrainingIdQueryValidator : AbstractValidator<GetTrainingSessionsByTrainingIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetTrainingSessionsByTrainingIdQueryValidator()
    {
        RuleFor(query => query.TrainingId).NotEmpty();
    }
}
