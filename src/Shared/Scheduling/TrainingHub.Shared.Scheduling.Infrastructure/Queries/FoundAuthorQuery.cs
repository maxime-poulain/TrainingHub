using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Reads who wrote a removed comment, for the administrator whose search is recorded (ADR 0222).</summary>
/// <remarks>
/// The one read that hands the author on. The search is part of the question, so without its record there is nothing to
/// read. The search holds no copy, so nothing is left to find once the account is erased.
/// </remarks>
public sealed class FoundAuthorQuery(SchedulingDbContext context) : IFoundAuthorQuery
{
    /// <inheritdoc />
    public async Task<FoundAuthorDto?> GetBySearchAsync(
        Guid commentReportId, Guid authorSearchId, Guid requestedBy, CancellationToken cancellationToken = default)
    {
        var removedId = RemovedAnswerId.Create(commentReportId);
        var searchId = AuthorSearchId.Create(authorSearchId);
        var administrator = UserId.Create(requestedBy);
        var author = await context.RemovedAnswers.AsNoTracking()
            .Where(removed => removed.Id == removedId
                && context.AuthorSearches.Any(search => search.Id == searchId
                    && search.RemovedAnswerId == removedId && search.RequestedBy == administrator))
            .Select(removed => removed.Author)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        return author is null ? null : new FoundAuthorDto(author.Value);
    }
}
