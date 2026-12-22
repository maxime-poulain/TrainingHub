using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetByTrainingSessionId;

/// <summary>
/// Refuses a <see cref="GetFeedbackByTrainingSessionIdQuery"/> whose identifier is empty.
/// </summary>
public sealed class GetFeedbackByTrainingSessionIdQueryValidator : AbstractValidator<GetFeedbackByTrainingSessionIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetFeedbackByTrainingSessionIdQueryValidator()
    {
        RuleFor(query => query.TrainingSessionId).NotEmpty();
    }
}
