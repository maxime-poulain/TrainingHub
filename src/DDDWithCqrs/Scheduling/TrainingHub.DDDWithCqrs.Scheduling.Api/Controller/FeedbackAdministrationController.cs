using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>What participants think of every completed session, as averages (ADR 0220).</summary>
[Route("Administration/feedback")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FeedbackAdministrationController(IQueryDispatcher queries) : AdministrationControllerBase
{
    /// <summary>List the surveyed sessions, the latest survey to close first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedHttpResponse<SurveyedSessionHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<SurveyedSessionHttpResponse>>> GetSurveyedSessionsAsync(
        [FromQuery] PaginationHttpRequest? pagination, CancellationToken cancellationToken = default)
    {
        var page = await queries.DispatchAsync(HttpToApplicationMappings.ToSurveyedSessionsQuery(pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }
}
