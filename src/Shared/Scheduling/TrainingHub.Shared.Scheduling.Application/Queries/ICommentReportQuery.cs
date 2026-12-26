using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads the reported comments for the administration, without who wrote them (ADR 0222).</summary>
public interface ICommentReportQuery
{
    /// <summary>
    /// Pages the reports with one status. Those that wait come oldest first, and the decided ones latest decision first.
    /// </summary>
    /// <param name="status">The name of a known status, or <see langword="null"/> for those that wait.</param>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The reports.</returns>
    Task<PagedResult<CommentReportDto>> GetPageAsync(
        string? status, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Reads one report.</summary>
    /// <param name="commentReportId">The report.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The report, or <see langword="null"/> once the author deleted an answer nobody had removed.</returns>
    Task<CommentReportDto?> GetByIdAsync(Guid commentReportId, CancellationToken cancellationToken = default);
}
