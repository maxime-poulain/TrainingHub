using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetPage;

/// <summary>Reads one page of every surveyed session for the administration, the latest survey to close first.</summary>
/// <param name="Paging">The page asked for.</param>
public sealed record GetSurveyedSessionsQuery(PageRequest Paging) : IQuery<PagedResult<SurveyedSessionDto>>;
