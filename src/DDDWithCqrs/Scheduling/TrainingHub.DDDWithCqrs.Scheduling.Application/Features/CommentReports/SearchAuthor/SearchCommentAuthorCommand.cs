using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.SearchAuthor;

/// <summary>Records a search for the author of a removed comment (ADR 0222).</summary>
/// <param name="AuthorSearchId">The identifier of the search, which the controller publishes.</param>
/// <param name="CommentReportId">The report of the comment.</param>
/// <param name="Reason">Why the administrator asks.</param>
public sealed record SearchCommentAuthorCommand(
    Guid AuthorSearchId, Guid CommentReportId, string Reason) : ICommand<Result>;

/// <summary>Runs <see cref="SearchCommentAuthorCommand"/> through the change both stacks share.</summary>
/// <param name="change">The steps of the moderation of comments.</param>
public sealed class SearchCommentAuthorCommandHandler(CommentModerationChange change) : ICommandHandler<SearchCommentAuthorCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(SearchCommentAuthorCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await change.SearchAuthorAsync(
            AuthorSearchId.Create(request.AuthorSearchId), request.CommentReportId, request.Reason, cancellationToken);
    }
}
