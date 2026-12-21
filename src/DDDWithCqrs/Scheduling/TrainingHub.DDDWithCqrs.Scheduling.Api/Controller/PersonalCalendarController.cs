using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.PersonalCalendars;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>The signed-in member’s own appointments.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PersonalCalendarController(IQueryDispatcher queries) : MemberControllerBase
{
    /// <summary>Read one page of confirmed attendance and assigned teaching.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedHttpResponse<PersonalCalendarEntryHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<PersonalCalendarEntryHttpResponse>>> GetPersonalCalendarAsync(
        [FromQuery] PaginationHttpRequest pagination, CancellationToken cancellationToken = default)
    {
        var page = await queries.DispatchAsync(pagination.ToPersonalCalendarQuery(), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }
}
