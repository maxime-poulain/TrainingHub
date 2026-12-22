namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A room was closed while a session has a class booked in it — the fact, as Scheduling publishes it to the consumer that writes to the responsible trainer.
/// </summary>
/// <remarks>
/// Staged once per session by the save that records the closure (ADR 0205). The consumer reads the
/// closure again when it writes, and writes nothing once it is lifted or no class is left in its rooms.
/// The reason of the closure stays with the administration, so it is not carried here.
/// </remarks>
/// <param name="RoomClosureId">The closure.</param>
/// <param name="TrainingSessionId">The session with at least one class in a closed room.</param>
/// <param name="TrainingId">The training the session delivers.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
public sealed record RoomClosureAffectedSessionIntegrationEvent(
    Guid RoomClosureId, Guid TrainingSessionId, Guid TrainingId, Guid TrainerId) : IntegrationEvent;
