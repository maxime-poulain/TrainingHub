using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;

/// <summary>
/// Turns Scheduling's request contracts into the commands and queries of this stack.
/// </summary>
/// <remarks>
/// It lives in the API project because it is the only place that knows both sides, and it is the
/// one place of the boundary that names a command or a query: the controllers name none.
/// </remarks>
public static class HttpToApplicationMappings
{
    /// <summary>
    /// Builds the command that starts a session. The identifier of the session is minted with it.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The command.</returns>
    public static CreateTrainingSessionCommand ToCommand(this CreateTrainingSessionHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new CreateTrainingSessionCommand { TrainingId = request.TrainingId };
    }

    /// <summary>
    /// Builds the command that plans an occurrence. The session comes from the route, and the
    /// identifier of the occurrence is minted with the command.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The command.</returns>
    public static PlanTrainingOccurrenceCommand ToCommand(
        this PlanTrainingOccurrenceHttpRequest request,
        Guid trainingSessionId)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The contract declares the three required, so model validation has already refused a
        // request that left one out: the defaults below are never what a caller meant.
        return new PlanTrainingOccurrenceCommand
        {
            TrainingSessionId = trainingSessionId,
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault()
        };
    }

    /// <summary>
    /// Builds the query that reads one of the caller's sessions.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The query.</returns>
    public static GetTrainingSessionByIdQuery ToGetTrainingSessionByIdQuery(Guid trainingSessionId) =>
        new(trainingSessionId);
}
