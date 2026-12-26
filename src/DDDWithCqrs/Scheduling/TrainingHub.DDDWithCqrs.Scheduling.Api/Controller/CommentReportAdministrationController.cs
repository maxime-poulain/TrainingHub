using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Http;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Controller;

/// <summary>
/// The reported comments, as the administration keeps or removes them, and the recorded search for whoever wrote a
/// removed one (ADR 0222).
/// </summary>
[Route("Administration/comment-reports")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CommentReportAdministrationController(ICommandDispatcher commands, IQueryDispatcher queries)
    : AdministrationControllerBase
{
    /// <summary>
    /// Lists the reports in one state, those that wait when none is asked. They come oldest first, the decided ones latest
    /// first.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedHttpResponse<CommentReportHttpResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedHttpResponse<CommentReportHttpResponse>>> GetCommentReportsAsync(
        [FromQuery] CommentReportFilterHttpRequest? filter,
        [FromQuery] PaginationHttpRequest? pagination,
        CancellationToken cancellationToken = default)
    {
        var page = await queries.DispatchAsync(filter.ToQuery(pagination), cancellationToken);

        return Ok(page.ToHttp(items => items.ToHttp()));
    }

    /// <summary>Reads one report, with the version a decision is taken on.</summary>
    /// <returns>200 with the report and its <c>ETag</c>, 404 when there is none or its author deleted the answer.</returns>
    [HttpGet("{commentReportId:guid}")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(CommentReportHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public Task<ActionResult> GetCommentReportByIdAsync(
        [NotEmptyIdentifier] Guid commentReportId, CancellationToken cancellationToken = default)
        => DescribedAsync(commentReportId, cancellationToken);

    /// <summary>
    /// Keeps a reported comment, or removes the whole answer it belongs to: both comments and all its stars. Whoever wrote
    /// it is warned by email, and can no longer comment from the third warning on.
    /// </summary>
    /// <param name="commentReportId">The report.</param>
    /// <param name="request">Kept or removed.</param>
    /// <param name="ifMatch">The <c>ETag</c> the administrator read, which this decision requires.</param>
    /// <param name="cancellationToken">Cancellation token for the asynchronous operation.</param>
    /// <returns>
    /// 200 with the report as it now stands and its new <c>ETag</c>, 400 on an unknown decision, 404 when the comment is
    /// gone, 409 when somebody decided before, 412 when the comment or its report changed since it was read, 428 without
    /// <c>If-Match</c>.
    /// </returns>
    [HttpPost("{commentReportId:guid}/decision")]
    [ProducesEntityTag]
    [ProducesResponseType(typeof(CommentReportHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status428PreconditionRequired)]
    public async Task<ActionResult> DecideCommentReportAsync(
        [NotEmptyIdentifier] Guid commentReportId,
        [FromBody] DecideCommentReportHttpRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        CancellationToken cancellationToken = default)
    {
        if (!EntityTag.TryParse(ifMatch, out var expectedVersion))
        {
            return this.PreconditionRequired();
        }

        var result = await commands.DispatchAsync(request.ToCommand(commentReportId, expectedVersion), cancellationToken);

        return await result.MatchAsync<ActionResult>(
            async () => await DescribedAsync(commentReportId, cancellationToken),
            errors => ValueTask.FromResult(this.RefusedDecision(errors)));
    }

    /// <summary>Records why an administrator looks for whoever wrote a removed comment. The answer is read at its address.</summary>
    /// <returns>
    /// 201 with the identifier and the address of the search, 400 without a reason of 1 to 500 characters, 404 when the
    /// comment is gone, 409 when it was not removed or TrainingHub forgot who wrote it.
    /// </returns>
    [HttpPost("{commentReportId:guid}/author-searches")]
    [ProducesResponseType(typeof(Guid), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Guid>> SearchCommentAuthorAsync(
        [NotEmptyIdentifier] Guid commentReportId,
        [FromBody] SearchCommentAuthorHttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = request.ToCommand(commentReportId);
        var result = await commands.DispatchAsync(command, cancellationToken);

        return result.Match<ActionResult<Guid>>(
            () => CreatedAtAction(
                "GetFoundAuthor", new { commentReportId, authorSearchId = command.AuthorSearchId }, command.AuthorSearchId),
            errors => this.RefusedModeration(errors));
    }

    /// <summary>Reads the member a search found. Only the administrator who made the search reads it.</summary>
    /// <returns>200 with the member's identifier, 404 when there is no such search of theirs or nobody left to find.</returns>
    [HttpGet("{commentReportId:guid}/author-searches/{authorSearchId:guid}")]
    [ProducesResponseType(typeof(FoundAuthorHttpResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FoundAuthorHttpResponse>> GetFoundAuthorAsync(
        [NotEmptyIdentifier] Guid commentReportId,
        [NotEmptyIdentifier] Guid authorSearchId,
        CancellationToken cancellationToken = default)
        => await queries.DispatchAsync(
            HttpToApplicationMappings.ToFoundAuthorQuery(commentReportId, authorSearchId), cancellationToken) is { } author
            ? Ok(author.ToHttp())
            : NotFound();

    private async Task<ActionResult> DescribedAsync(Guid commentReportId, CancellationToken cancellationToken)
    {
        if (await queries.DispatchAsync(HttpToApplicationMappings.ToCommentReportByIdQuery(commentReportId), cancellationToken) is not { } report)
        {
            return NotFound();
        }

        this.SetETag(report.RowVersion);
        return Ok(report.ToHttp());
    }
}
