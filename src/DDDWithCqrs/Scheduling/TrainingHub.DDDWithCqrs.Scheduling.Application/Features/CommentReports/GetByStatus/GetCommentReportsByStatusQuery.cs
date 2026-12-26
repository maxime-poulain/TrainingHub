using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetByStatus;

/// <summary>Reads one page of the reports in one state (ADR 0222).</summary>
/// <param name="Status">The name of the state, or <see langword="null"/> for those that wait.</param>
/// <param name="Paging">The page.</param>
public sealed record GetCommentReportsByStatusQuery(string? Status, PageRequest Paging) : IQuery<PagedResult<CommentReportDto>>;
