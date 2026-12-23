using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Api.Http;

/// <summary>The status of a refused make-up, the same for its participant and its trainer in both hosts.</summary>
public static class MakeUpRefusals
{
    private static readonly HashSet<ErrorCode> Conflicts =
    [
        ErrorCodes.ConcurrencyConflict,
        EnrollmentErrorCodes.NotActive,
        MakeUpErrorCodes.AlreadyOpen,
        MakeUpErrorCodes.AlreadyMadeUp,
        MakeUpErrorCodes.Changed,
        MakeUpErrorCodes.ProposalExpired,
        MakeUpErrorCodes.ClassStarted,
        MakeUpErrorCodes.NoProposalLeft
    ];

    /// <summary>Answers a refusal: 404 for what is not the caller's, 409 for what changed meanwhile, 400 otherwise.</summary>
    /// <param name="controller">The controller that answers.</param>
    /// <param name="errors">Why the make-up was refused.</param>
    /// <returns>The response.</returns>
    public static ActionResult RefusedMakeUp(this ControllerBase controller, IReadOnlyErrorCollection errors)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(errors);

        return errors.Any(error => error.ErrorCode == ErrorCodes.NotFound || error.ErrorCode == TrainingSessionErrorCodes.UnknownOccurrence)
            ? controller.NotFound()
            : controller.Problem(
                errors.Any(error => Conflicts.Contains(error.ErrorCode)) ? StatusCodes.Status409Conflict : StatusCodes.Status400BadRequest,
                errors);
    }
}
