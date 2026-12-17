namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A participant is due the reminder of an occurrence that starts within a day — the fact, as
/// Scheduling publishes it to the consumer that writes to them.
/// </summary>
/// <remarks>
/// Staged in Scheduling's own outbox by the batch that found the reminder due, in the save that
/// records it in the reminder ledger, so a reminder is staged once (ADR 0132, ADR 0140). One fact
/// per participant and occurrence: the outbox then settles each participant's reminder on its own,
/// and a failed delivery is retried for that participant alone (ADR 0034).
/// <para>
/// It carries the start the reminder was due for. The consumer reads the occurrence when it writes,
/// and writes nothing when it has moved since: the new start is due a reminder of its own.
/// </para>
/// </remarks>
/// <param name="EnrollmentId">The enrollment whose holder is reminded.</param>
/// <param name="TrainingSessionId">The session the occurrence belongs to.</param>
/// <param name="TrainingOccurrenceId">The occurrence that starts within a day.</param>
/// <param name="TrainingId">The training the session delivers.</param>
/// <param name="TrainerId">The trainer who gives the session.</param>
/// <param name="ParticipantId">The account that holds the enrollment.</param>
/// <param name="StartsAt">When the occurrence starts, as the reminder was found due.</param>
public sealed record TrainingOccurrenceReminderDueIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    DateTimeOffset StartsAt) : IntegrationEvent;
