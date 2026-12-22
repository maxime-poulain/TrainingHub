using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.PersonalCalendars.GetExportByCurrentMember;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Api.Http;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>The signed-in member’s own appointments.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PersonalCalendarController(IQueryDispatcher queries, CommitmentCalendarFile file) : MemberControllerBase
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

    /// <summary>Download every commitment as an iCalendar file.</summary>
    /// <remarks>
    /// Importing a later file updates the events of an earlier one. A canceled, declined or postponed
    /// class is marked as canceled. The file holds no remote link, address or access instructions
    /// (CAL-13 to CAL-17).
    /// </remarks>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The file, or 204 when there is no commitment to write.</returns>
    [HttpGet("export")]
    [Produces(CommitmentCalendarFile.ContentType)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> GetPersonalCalendarExportAsync(CancellationToken cancellationToken = default)
        => this.CommitmentsFile(await queries.DispatchAsync(new GetPersonalCalendarExportByCurrentMemberQuery(), cancellationToken), file);
}
