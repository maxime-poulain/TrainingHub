using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetFoundAuthor;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.CommentReports.GetFoundAuthor;

/// <summary>Runs <see cref="GetFoundAuthorBySearchQuery"/> through the reading both stacks share.</summary>
/// <param name="authors">The reading.</param>
/// <param name="currentUserService">The administrator who asks.</param>
public sealed class GetFoundAuthorBySearchQueryHandler(IFoundAuthorQuery authors, ICurrentUserService currentUserService)
    : IQueryHandler<GetFoundAuthorBySearchQuery, FoundAuthorDto?>
{
    /// <inheritdoc />
    public async ValueTask<FoundAuthorDto?> Handle(GetFoundAuthorBySearchQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await authors.GetBySearchAsync(
            request.CommentReportId, request.AuthorSearchId, currentUserService.UserId, cancellationToken);
    }
}
