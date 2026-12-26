using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetFoundAuthor;

/// <summary>Reads what a search for the author of a removed comment answers, if the caller made it (ADR 0222).</summary>
/// <param name="CommentReportId">The report of the comment.</param>
/// <param name="AuthorSearchId">The search.</param>
public sealed record GetFoundAuthorBySearchQuery(Guid CommentReportId, Guid AuthorSearchId) : IQuery<FoundAuthorDto?>;
