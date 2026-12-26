using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Report;

/// <summary>Refuses a <see cref="ReportCommentCommand"/> whose identifier is empty.</summary>
public sealed class ReportCommentCommandValidator : AbstractValidator<ReportCommentCommand>
{
    /// <summary>Declares the rules.</summary>
    public ReportCommentCommandValidator()
    {
        RuleFor(command => command.CommentId).NotEmpty();
    }
}
