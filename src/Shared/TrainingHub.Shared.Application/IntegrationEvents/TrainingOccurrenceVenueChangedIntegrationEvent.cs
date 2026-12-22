namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// One class of a session is held in another place.
/// </summary>
/// <remarks>
/// Scheduling stages it with the save that confirmed the move. It carries neither the address nor the
/// reason: a consumer reads the place in force when it writes, and says nothing when a later change
/// replaced this one (ADR 0195).
/// </remarks>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="TrainingOccurrenceId">The class that moves.</param>
/// <param name="TrainingId">The training whose title identifies the class.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="AssignedTrainerId">The trainer who teaches the class: the same one, or a colleague.</param>
/// <param name="ChangedAt">When the move was confirmed, which tells it from a later one.</param>
public sealed record TrainingOccurrenceVenueChangedIntegrationEvent(
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    Guid AssignedTrainerId,
    DateTimeOffset ChangedAt) : IntegrationEvent;
