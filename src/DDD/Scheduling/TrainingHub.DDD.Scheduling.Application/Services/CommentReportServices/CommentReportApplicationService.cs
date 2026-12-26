using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.CommentReportServices;

/// <inheritdoc />
public sealed class CommentReportApplicationService(
    CommentModerationChange change,
    ICommentReportQuery reports,
    IFoundAuthorQuery authors,
    ICurrentUserService currentUserService)
    : ICommentReportApplicationService
{
    /// <inheritdoc />
    public Task<Result> ReportAsync(Guid commentId, string ground, CancellationToken cancellationToken = default)
        => change.ReportAsync(commentId, ground, cancellationToken);

    /// <inheritdoc />
    public Task<Result> DecideAsync(
        Guid commentReportId, string decision, byte[] expectedVersion, CancellationToken cancellationToken = default)
        => change.DecideAsync(commentReportId, decision, expectedVersion, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<Guid>> CreateAuthorSearchAsync(
        Guid commentReportId, string reason, CancellationToken cancellationToken = default)
    {
        var id = AuthorSearchId.Generate();
        var result = await change.SearchAuthorAsync(id, commentReportId, reason, cancellationToken);

        return result.Match(() => Result<Guid>.Success(id.Value), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    public Task<PagedResult<CommentReportDto>> GetByStatusAsync(
        string? status, PageRequest paging, CancellationToken cancellationToken = default)
        => reports.GetPageAsync(status, paging, cancellationToken);

    /// <inheritdoc />
    public Task<CommentReportDto?> GetByIdAsync(Guid commentReportId, CancellationToken cancellationToken = default)
        => reports.GetByIdAsync(commentReportId, cancellationToken);

    /// <inheritdoc />
    public Task<FoundAuthorDto?> GetFoundAuthorAsync(
        Guid commentReportId, Guid authorSearchId, CancellationToken cancellationToken = default)
        => authors.GetBySearchAsync(commentReportId, authorSearchId, currentUserService.UserId, cancellationToken);
}
