using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Api.Authorization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>Find enrolled participants and read their history across trainers.</summary>
/// <remarks>The base requires a trainer. The member policy excludes an administrator even with a trainer claim.</remarks>
[Authorize(Policy = MemberPolicy.Name)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ParticipantHistoryController(
    IQueryDispatcher queryDispatcher)
    : ApiControllerBase
{
    /// <summary>Find participants with a retained enrollment by exact first and last name.</summary>
    [HttpGet("participants")]
    [ProducesResponseType(typeof(PagedHttpResponse<EnrolledParticipantHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<EnrolledParticipantHttpResponse>>> SearchEnrolledParticipantsAsync(
        [FromQuery, Required, StringLength(50)] string firstname,
        [FromQuery, Required, StringLength(50)] string lastname,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToEnrolledParticipantsQuery(firstname, lastname, pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Read the participant’s latest eligible evaluations across sessions, newest occurrence first.</summary>
    [HttpGet("participants/{participantId:guid}/history")]
    [ProducesResponseType(typeof(PagedHttpResponse<ParticipantHistoryEntryHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<ParticipantHistoryEntryHttpResponse>>> GetParticipantHistoryAsync(
        [NotEmptyIdentifier] Guid participantId,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queryDispatcher.DispatchAsync(
            HttpToApplicationMappings.ToParticipantHistoryQuery(participantId, pagination), cancellationToken);
        return Ok(page.ToHttp(items => items.ToHttp()));
    }
}
