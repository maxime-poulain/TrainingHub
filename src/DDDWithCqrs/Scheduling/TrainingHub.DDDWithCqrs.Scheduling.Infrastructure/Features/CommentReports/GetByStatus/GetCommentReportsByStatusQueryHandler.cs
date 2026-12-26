using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetByStatus;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.CommentReports.GetByStatus;

/// <summary>Runs <see cref="GetCommentReportsByStatusQuery"/> through the reading both stacks share.</summary>
/// <param name="reports">The reading.</param>
public sealed class GetCommentReportsByStatusQueryHandler(ICommentReportQuery reports)
    : IQueryHandler<GetCommentReportsByStatusQuery, PagedResult<CommentReportDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<CommentReportDto>> Handle(GetCommentReportsByStatusQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await reports.GetPageAsync(request.Status, request.Paging, cancellationToken);
    }
}
