using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Decide;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetByStatus;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetFoundAuthor;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Report;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.SearchAuthor;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.CommentReports.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.CommentReports.GetByStatus;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.CommentReports.GetFoundAuthor;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Features.CommentReports;

/// <summary>Run every moderation scenario through the commands and the query handlers.</summary>
public sealed class CommentReportHandlerTests : CommentModerationChangeTests
{
    /// <inheritdoc />
    protected override Task<Result> ReportAsync(CommentModerationChange change, Guid commentId, string ground)
        => new ReportCommentCommandHandler(change).Handle(new ReportCommentCommand(commentId, ground), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<Result> DecideAsync(CommentModerationChange change, Guid commentReportId, string decision, byte[] version)
        => new DecideCommentReportCommandHandler(change)
            .Handle(new DecideCommentReportCommand(commentReportId, decision, version), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override async Task<Result<Guid>> SearchAsync(CommentModerationChange change, Guid commentReportId, string reason)
    {
        var id = Guid.NewGuid();
        var result = await new SearchCommentAuthorCommandHandler(change)
            .Handle(new SearchCommentAuthorCommand(id, commentReportId, reason), CancellationToken.None);

        return result.Match(() => Result<Guid>.Success(id), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    protected override Task<PagedResult<CommentReportDto>> PageAsync(CommentReportQuery query, string? status, PageRequest paging)
        => new GetCommentReportsByStatusQueryHandler(query)
            .Handle(new GetCommentReportsByStatusQuery(status, paging), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<CommentReportDto?> ReadAsync(CommentReportQuery query, Guid commentReportId)
        => new GetCommentReportByIdQueryHandler(query)
            .Handle(new GetCommentReportByIdQuery(commentReportId), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<FoundAuthorDto?> FindAsync(
        FoundAuthorQuery query, ICurrentUserService caller, Guid commentReportId, Guid authorSearchId)
        => new GetFoundAuthorBySearchQueryHandler(query, caller)
            .Handle(new GetFoundAuthorBySearchQuery(commentReportId, authorSearchId), CancellationToken.None).AsTask();
}
