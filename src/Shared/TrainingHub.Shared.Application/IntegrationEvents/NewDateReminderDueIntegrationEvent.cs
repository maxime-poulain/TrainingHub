namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A class has waited two weeks for a new date — the fact, as Scheduling publishes it to the consumer that writes to its responsible trainer.
/// </summary>
/// <remarks>
/// Staged by the batch that found it due, in the save that records its line in the follow-up
/// ledger, so it is staged once per postponement (ADR 0197). It asks for a date and sets no deadline. The consumer reads the class
/// again when it writes, and writes nothing once a new date is set or the class is canceled.
/// </remarks>
/// <param name="TrainingSessionId">The session the class belongs to.</param>
/// <param name="TrainingOccurrenceId">The class postponed without a new date.</param>
/// <param name="TrainingId">The training the session delivers.</param>
/// <param name="TrainerId">The trainer responsible for the session.</param>
/// <param name="StartsAt">When the class was to start before it was postponed.</param>
/// <param name="PostponedAt">When it was postponed, which tells this postponement from a later one.</param>
public sealed record NewDateReminderDueIntegrationEvent(
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    DateTimeOffset StartsAt,
    DateTimeOffset PostponedAt) : IntegrationEvent;
