namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A participant is due the reminder of a feedback survey that closes within a day and that they have not
/// answered — the fact, as Scheduling publishes it to the consumer that writes to them.
/// </summary>
/// <remarks>
/// Staged by the batch that found the survey about to close, in the save that records the survey in the
/// reminder ledger, so a survey is reminded of once (ADR 0221). One fact per participant, so that a failed
/// delivery is retried for that participant alone (ADR 0034). It names no answer and nobody who gave one. The
/// consumer reads the invitation again when it writes, and writes nothing once the participant has answered,
/// is no longer invited, or the survey has closed.
/// </remarks>
/// <param name="EnrollmentId">The enrollment invited to answer.</param>
/// <param name="TrainingId">The training the session delivered.</param>
public sealed record FeedbackReminderDueIntegrationEvent(Guid EnrollmentId, Guid TrainingId) : IntegrationEvent;
