using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.Answer;

/// <summary>
/// Refuses a <see cref="GiveFeedbackCommand"/> whose identifier is empty. The scale is the domain's to check.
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
