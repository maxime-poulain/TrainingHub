using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>Whether the signed-in member may answer surveys. Nobody else reads it, administrators included (ADR 0225).</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FeedbackRightController(IQueryDispatcher queries) : MemberControllerBase
{
    /// <summary>Reads the caller's active warnings, and until when their right to answer is suspended.</summary>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>200 OK, with nothing against a member who was never warned.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(FeedbackRightHttpResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<FeedbackRightHttpResponse>> GetFeedbackRightAsync(CancellationToken cancellationToken = default)
        => Ok((await queries.DispatchAsync(
            HttpToApplicationMappings.ToGetFeedbackRightByCurrentMemberQuery(), cancellationToken)).ToHttp());
}
