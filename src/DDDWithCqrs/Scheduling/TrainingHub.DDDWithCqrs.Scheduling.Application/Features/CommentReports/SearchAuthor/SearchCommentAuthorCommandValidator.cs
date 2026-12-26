using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.SearchAuthor;

/// <summary>Refuses a <see cref="SearchCommentAuthorCommand"/> whose identifiers are empty.</summary>
public sealed class SearchCommentAuthorCommandValidator : AbstractValidator<SearchCommentAuthorCommand>
{
    /// <summary>Declares the rules.</summary>
    public SearchCommentAuthorCommandValidator()
    {
        RuleFor(command => command.AuthorSearchId).NotEmpty();
        RuleFor(command => command.CommentReportId).NotEmpty();
    }
}
