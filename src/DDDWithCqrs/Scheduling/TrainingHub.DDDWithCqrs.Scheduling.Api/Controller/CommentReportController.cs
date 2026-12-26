using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;
using TrainingHub.Shared.Scheduling.Api.Http;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>
/// The door through which anybody reports a comment they read (ADR 0222).
/// </summary>
/// <remarks>
/// <see cref="AnonymousControllerBase"/>: comments are public, so the trainer one is about and a visitor report them in
/// the same way, without an account. Nothing here records who did.
/// </remarks>
public sealed class CommentReportController(ICommandDispatcher commands) : AnonymousControllerBase
{
    /// <summary>
    /// Reports an insulting or discriminatory comment. It stays readable until the administration decides.
    /// </summary>
    /// <param name="commentId">The comment, as its readers know it.</param>
    /// <param name="request">Why it is reported.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 204 once the comment waits for a decision, also when somebody reported it before, 400 on an unknown ground, 404
    /// when the comment is gone, 409 when the administration already kept it or it changed at the same time.
    /// </returns>
    [HttpPost("{commentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult> ReportCommentAsync(
        [NotEmptyIdentifier] Guid commentId,
        [FromBody] ReportCommentHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await commands.DispatchAsync(request.ToCommand(commentId), cancellationToken);

        return result.Match<ActionResult>(NoContent, this.RefusedModeration);
    }
}
