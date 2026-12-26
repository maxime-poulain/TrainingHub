using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Decide;

/// <summary>Refuses a <see cref="DecideCommentReportCommand"/> whose identifier is empty.</summary>
public sealed class DecideCommentReportCommandValidator : AbstractValidator<DecideCommentReportCommand>
{
    /// <summary>Declares the rules.</summary>
    public DecideCommentReportCommandValidator()
    {
        RuleFor(command => command.CommentReportId).NotEmpty();
    }
}
