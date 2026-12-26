using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainerId;

/// <summary>
/// Refuses a <see cref="GetReviewsByTrainerIdQuery"/> whose trainer is empty.
/// </summary>
public sealed class GetReviewsByTrainerIdQueryValidator : AbstractValidator<GetReviewsByTrainerIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetReviewsByTrainerIdQueryValidator()
    {
        RuleFor(query => query.TrainerId).NotEmpty();
    }
}
