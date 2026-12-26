using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

namespace TrainingHub.DDD.Scheduling.Application.Services.CommentReportServices;

/// <summary>The comments somebody reports, and what the administration does about them (ADR 0222).</summary>
public interface ICommentReportApplicationService
{
    /// <summary>Reports a comment. Visitors keep reading it until the administration decides.</summary>
    /// <param name="commentId">The comment, as its readers know it.</param>
    /// <param name="ground">Why it is reported.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when the comment already waits for a decision, or why the report was refused.</returns>
    Task<Result> ReportAsync(Guid commentId, string ground, CancellationToken cancellationToken = default);

    /// <summary>Keeps a reported comment, or removes the whole answer it belongs to and warns its author.</summary>
    /// <param name="commentReportId">The report.</param>
    /// <param name="decision">Kept or removed.</param>
    /// <param name="expectedVersion">The version the administrator read.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why nothing was decided.</returns>
    Task<Result> DecideAsync(
        Guid commentReportId, string decision, byte[] expectedVersion, CancellationToken cancellationToken = default);

    /// <summary>Records a search for the author of a removed comment.</summary>
    /// <param name="commentReportId">The report of the comment.</param>
    /// <param name="reason">Why the administrator asks.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The identifier of the search, or why it was refused.</returns>
    Task<Result<Guid>> CreateAuthorSearchAsync(
        Guid commentReportId, string reason, CancellationToken cancellationToken = default);

    /// <summary>Pages the reports with one status.</summary>
    /// <param name="status">The name of a known status, or <see langword="null"/> for those that wait.</param>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The reports, those that wait oldest first.</returns>
    Task<PagedResult<CommentReportDto>> GetByStatusAsync(
        string? status, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Reads one report.</summary>
    /// <param name="commentReportId">The report.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The report, or <see langword="null"/> once the author deleted an answer nobody had removed.</returns>
    Task<CommentReportDto?> GetByIdAsync(Guid commentReportId, CancellationToken cancellationToken = default);

    /// <summary>Reads what a search answers, for the administrator who made it.</summary>
    /// <param name="commentReportId">The report of the comment.</param>
    /// <param name="authorSearchId">The search.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The author, or <see langword="null"/> when there is no such search or nobody left to find.</returns>
    Task<FoundAuthorDto?> GetFoundAuthorAsync(
        Guid commentReportId, Guid authorSearchId, CancellationToken cancellationToken = default);
}
