using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetById;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.CommentReports.GetById;

/// <summary>Runs <see cref="GetCommentReportByIdQuery"/> through the reading both stacks share.</summary>
/// <param name="reports">The reading.</param>
public sealed class GetCommentReportByIdQueryHandler(ICommentReportQuery reports)
    : IQueryHandler<GetCommentReportByIdQuery, CommentReportDto?>
{
    /// <inheritdoc />
    public async ValueTask<CommentReportDto?> Handle(GetCommentReportByIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await reports.GetByIdAsync(request.CommentReportId, cancellationToken);
    }
}
