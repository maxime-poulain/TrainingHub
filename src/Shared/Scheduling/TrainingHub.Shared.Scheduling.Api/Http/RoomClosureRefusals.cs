using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Api.Http;

/// <summary>The status of a closure that cannot be lifted, the same in both hosts.</summary>
public static class RoomClosureRefusals
{
    /// <summary>Answers a refusal: 404 for no such closure, 409 for one that no longer holds or changed meanwhile.</summary>
    /// <param name="controller">The controller that answers.</param>
    /// <param name="errors">Why the closure cannot be lifted.</param>
    /// <returns>The response.</returns>
    public static ActionResult RefusedLift(this ControllerBase controller, IReadOnlyErrorCollection errors)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(errors);

        return errors.Any(error => error.ErrorCode == ErrorCodes.NotFound)
            ? controller.NotFound()
            : controller.Problem(StatusCodes.Status409Conflict, errors);
    }
}
