namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// One day of a published training session was moved — the fact, as Scheduling publishes it to
/// consumers outside the transaction that decided it.
/// </summary>
/// <remarks>
/// Staged in Scheduling's own outbox by the save that moved the day (ADR 0132), and waited on by
/// the notice to the session's participants.
/// <para>
/// Both schedules travel, because the move is the pair: a consumer that looked up the day's
/// schedule later could read a second move instead of this one. The reason travels as its category,
/// and the note does not: it may say why a trainer could not come, and travels on no event.
/// </para>
/// </remarks>
/// <param name="TrainingSessionId">The identifier of the session whose day was moved.</param>
/// <param name="TrainingId">The training the session is planned for.</param>
/// <param name="TrainingOccurrenceId">The day that was moved.</param>
/// <param name="PreviousStartsAt">When the day was to begin.</param>
/// <param name="PreviousEndsAt">When the day was to end.</param>
/// <param name="NewStartsAt">When the day begins instead.</param>
/// <param name="NewEndsAt">When the day ends instead.</param>
/// <param name="Reason">The name of the reschedule reason, <c>Planned</c> or <c>Unforeseen</c>.</param>
public sealed record TrainingOccurrenceRescheduledIntegrationEvent(
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid TrainingOccurrenceId,
    DateTimeOffset PreviousStartsAt,
    DateTimeOffset PreviousEndsAt,
    DateTimeOffset NewStartsAt,
    DateTimeOffset NewEndsAt,
    string Reason) : IntegrationEvent;
