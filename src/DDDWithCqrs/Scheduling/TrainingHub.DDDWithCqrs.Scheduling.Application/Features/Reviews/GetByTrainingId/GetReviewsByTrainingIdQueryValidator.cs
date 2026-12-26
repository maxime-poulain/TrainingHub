using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainingId;

/// <summary>
/// Refuses a <see cref="GetReviewsByTrainingIdQuery"/> whose training is empty.
/// </summary>
public sealed class GetReviewsByTrainingIdQueryValidator : AbstractValidator<GetReviewsByTrainingIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetReviewsByTrainingIdQueryValidator()
    {
        RuleFor(query => query.TrainingId).NotEmpty();
    }
}
