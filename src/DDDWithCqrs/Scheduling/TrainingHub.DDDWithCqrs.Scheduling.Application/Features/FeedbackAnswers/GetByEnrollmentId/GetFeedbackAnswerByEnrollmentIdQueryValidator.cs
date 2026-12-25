using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.GetByEnrollmentId;

/// <summary>
/// Refuses a <see cref="GetFeedbackAnswerByEnrollmentIdQuery"/> whose identifier is empty.
/// </summary>
public sealed class GetFeedbackAnswerByEnrollmentIdQueryValidator : AbstractValidator<GetFeedbackAnswerByEnrollmentIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetFeedbackAnswerByEnrollmentIdQueryValidator()
    {
        RuleFor(query => query.EnrollmentId).NotEmpty();
    }
}
