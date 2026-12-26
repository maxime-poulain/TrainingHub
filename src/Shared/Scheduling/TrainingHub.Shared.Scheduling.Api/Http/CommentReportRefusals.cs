using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AuthorSearchAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Api.Http;

/// <summary>The status of a refused report, decision or search, the same in both hosts.</summary>
public static class CommentReportRefusals
{
    private static readonly HashSet<ErrorCode> Conflicts =
    [
        ErrorCodes.ConcurrencyConflict,
        FeedbackAnswerErrorCodes.CommentKept,
        FeedbackAnswerErrorCodes.ReportAlreadyDecided,
        AuthorSearchErrorCodes.CommentNotRemoved,
        AuthorSearchErrorCodes.AuthorForgotten
    ];

    /// <summary>
    /// Answers a report or a search refused: 404 for a comment that is gone, 409 for one in another state, 400 otherwise.
    /// </summary>
    /// <param name="controller">The controller that answers.</param>
    /// <param name="errors">Why it was refused.</param>
    /// <returns>The response.</returns>
    public static ActionResult RefusedModeration(this ControllerBase controller, IReadOnlyErrorCollection errors)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(errors);

        if (errors.Any(error => error.ErrorCode == ErrorCodes.NotFound))
        {
            return controller.NotFound();
        }

        return controller.Problem(
            errors.Any(error => Conflicts.Contains(error.ErrorCode)) ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
            errors);
    }

    /// <summary>Answers a decision refused: 412 when it was taken on another version, otherwise as the others.</summary>
    /// <param name="controller">The controller that answers.</param>
    /// <param name="errors">Why it was refused.</param>
    /// <returns>The response.</returns>
    public static ActionResult RefusedDecision(this ControllerBase controller, IReadOnlyErrorCollection errors)
    {
        ArgumentNullException.ThrowIfNull(errors);

        return errors.Any(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict)
            ? controller.Problem(StatusCodes.Status412PreconditionFailed, errors)
            : controller.RefusedModeration(errors);
    }
}
