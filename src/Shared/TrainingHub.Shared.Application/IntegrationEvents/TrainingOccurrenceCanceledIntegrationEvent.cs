namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// One class of a session was called off for good, and the session goes on with the others.
/// </summary>
/// <remarks>
/// Scheduling stages it with the save that called the class off. It carries the cause and never the
/// note (ADR 0194).
/// </remarks>
/// <param name="TrainingSessionId">The session that goes on.</param>
/// <param name="TrainingOccurrenceId">The class that was called off.</param>
/// <param name="TrainingId">The training whose title identifies the class.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="AssignedTrainerId">The trainer who was to teach the class: the same one, or a colleague.</param>
/// <param name="Cause">Why the class was called off.</param>
/// <param name="StartsAt">When it was to start.</param>
/// <param name="WasAskedBack">
/// Whether the cancellation ended a request to the assigned trainer to give the class back, which they no longer have
/// to answer. A fact stored before it was told says no.
/// </param>
public sealed record TrainingOccurrenceCanceledIntegrationEvent(
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    Guid AssignedTrainerId,
    string Cause,
    DateTimeOffset StartsAt,
    bool WasAskedBack = false) : IntegrationEvent;
