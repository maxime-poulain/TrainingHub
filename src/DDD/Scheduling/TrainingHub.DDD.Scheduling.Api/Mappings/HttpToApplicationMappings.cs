using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.DDD.Scheduling.Api.Mappings;

/// <summary>
/// Turns Scheduling's request contracts into the messages this stack's application services accept.
/// </summary>
/// <remarks>
/// It lives in the API project because it is the only place that knows both sides. The contracts
/// are shared with the CQRS stack; what they are translated into is not, which is exactly why the
/// translation is per stack while the contract is not.
/// </remarks>
public static class HttpToApplicationMappings
{
    /// <summary>
    /// Builds the creation request for <c>ITrainingSessionApplicationService.CreateAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingSessionCreationRequest ToApplicationRequest(this CreateTrainingSessionHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainingSessionCreationRequest { TrainingId = request.TrainingId };
    }

    /// <summary>
    /// Builds the planning request for <c>ITrainingSessionApplicationService.PlanOccurrenceAsync</c>.
    /// The session is passed alongside, not inside: it comes from the route, not from the body.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingOccurrencePlanningRequest ToApplicationRequest(this PlanTrainingOccurrenceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The contract declares the three required, so model validation has already refused a
        // request that left one out: the defaults below are never what a caller meant.
        return new TrainingOccurrencePlanningRequest
        {
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault()
        };
    }
}
