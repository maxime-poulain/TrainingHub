using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>What the participants of a trainer's completed session think of it, as averages (ADR 0204).</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FeedbackController(IQueryDispatcher queries) : ApiControllerBase
{
    /// <summary>
    /// Reads the survey of one of the caller's sessions: its averages once it has closed with 5 answers or more, and
    /// otherwise only why there is nothing to read.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 OK with what can be read.
    /// 404 Not Found when the caller has no such session, or the session has no survey.
    /// </returns>
    [HttpGet("{trainingSessionId:guid}")]
    [ProducesResponseType(typeof(SessionFeedbackHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SessionFeedbackHttpResponse>> GetSessionFeedbackAsync(
        [NotEmptyIdentifier] Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var feedback = await queries.DispatchAsync(
            HttpToApplicationMappings.ToGetFeedbackByTrainingSessionIdQuery(trainingSessionId), cancellationToken);
        return feedback is null ? NotFound() : Ok(feedback.ToHttp());
    }
}
