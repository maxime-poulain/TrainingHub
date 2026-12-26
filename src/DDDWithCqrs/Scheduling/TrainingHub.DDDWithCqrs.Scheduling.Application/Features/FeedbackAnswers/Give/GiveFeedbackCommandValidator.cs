using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Give;

/// <summary>
/// Refuses a <see cref="GiveFeedbackCommand"/> whose identifier is empty. The domain checks the reviews.
/// </summary>
public sealed class GiveFeedbackCommandValidator : AbstractValidator<GiveFeedbackCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GiveFeedbackCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
