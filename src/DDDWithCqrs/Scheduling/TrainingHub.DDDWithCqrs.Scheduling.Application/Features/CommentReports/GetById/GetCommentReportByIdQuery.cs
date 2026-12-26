using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetById;

/// <summary>Reads one report of a comment (ADR 0222).</summary>
/// <param name="CommentReportId">The report.</param>
public sealed record GetCommentReportByIdQuery(Guid CommentReportId) : IQuery<CommentReportDto?>;
