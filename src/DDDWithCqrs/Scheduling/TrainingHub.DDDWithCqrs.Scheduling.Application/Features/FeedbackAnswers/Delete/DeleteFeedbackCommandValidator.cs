using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Delete;

/// <summary>
/// Refuses a <see cref="DeleteFeedbackCommand"/> whose identifier is empty.
/// </summary>
public sealed class DeleteFeedbackCommandValidator : AbstractValidator<DeleteFeedbackCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public DeleteFeedbackCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
