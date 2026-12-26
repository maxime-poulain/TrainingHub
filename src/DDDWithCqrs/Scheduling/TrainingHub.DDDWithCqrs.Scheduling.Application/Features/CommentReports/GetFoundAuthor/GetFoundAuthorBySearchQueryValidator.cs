using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetFoundAuthor;

/// <summary>Refuses a <see cref="GetFoundAuthorBySearchQuery"/> whose identifiers are empty.</summary>
public sealed class GetFoundAuthorBySearchQueryValidator : AbstractValidator<GetFoundAuthorBySearchQuery>
{
    /// <summary>Declares the rules.</summary>
    public GetFoundAuthorBySearchQueryValidator()
    {
        RuleFor(query => query.CommentReportId).NotEmpty();
        RuleFor(query => query.AuthorSearchId).NotEmpty();
    }
}
