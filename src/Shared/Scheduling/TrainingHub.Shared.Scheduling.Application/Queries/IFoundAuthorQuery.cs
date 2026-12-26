using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads what a recorded search for the author of a removed comment answers (ADR 0222).</summary>
/// <remarks>Apart from the other reads of the reports, so that a single adapter learns who wrote a comment.</remarks>
public interface IFoundAuthorQuery
{
    /// <summary>Reads who wrote the comment a search is about.</summary>
    /// <param name="commentReportId">The report of the comment.</param>
    /// <param name="authorSearchId">The search.</param>
    /// <param name="requestedBy">The account that asks. Only the administrator who made the search reads its answer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The author, or <see langword="null"/> when the caller made no such search, their account was erased or
    /// retention had forgotten who they are.
    /// </returns>
    Task<FoundAuthorDto?> GetBySearchAsync(
        Guid commentReportId, Guid authorSearchId, Guid requestedBy, CancellationToken cancellationToken = default);
}
