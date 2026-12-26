using TrainingHub.DDD.Scheduling.Application.Services.CommentReportServices;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.CommentReportServices;

/// <summary>Run every moderation scenario through the classic service.</summary>
public sealed class CommentReportApplicationServiceTests : CommentModerationChangeTests
{
    /// <inheritdoc />
    protected override Task<Result> ReportAsync(CommentModerationChange change, Guid commentId, string ground)
        => Service(change: change).ReportAsync(commentId, ground);

    /// <inheritdoc />
    protected override Task<Result> DecideAsync(CommentModerationChange change, Guid commentReportId, string decision, byte[] version)
        => Service(change: change).DecideAsync(commentReportId, decision, version);

    /// <inheritdoc />
    protected override Task<Result<Guid>> SearchAsync(CommentModerationChange change, Guid commentReportId, string reason)
        => Service(change: change).CreateAuthorSearchAsync(commentReportId, reason);

    /// <inheritdoc />
    protected override Task<PagedResult<CommentReportDto>> PageAsync(CommentReportQuery query, string? status, PageRequest paging)
        => Service(reports: query).GetByStatusAsync(status, paging);

    /// <inheritdoc />
    protected override Task<CommentReportDto?> ReadAsync(CommentReportQuery query, Guid commentReportId)
        => Service(reports: query).GetByIdAsync(commentReportId);

    /// <inheritdoc />
    protected override Task<FoundAuthorDto?> FindAsync(
        FoundAuthorQuery query, ICurrentUserService caller, Guid commentReportId, Guid authorSearchId)
        => Service(authors: query, caller: caller).GetFoundAuthorAsync(commentReportId, authorSearchId);

    private static CommentReportApplicationService Service(CommentModerationChange? change = null,
        CommentReportQuery? reports = null, FoundAuthorQuery? authors = null, ICurrentUserService? caller = null)
        => new(change!, reports!, authors!, caller!);
}
