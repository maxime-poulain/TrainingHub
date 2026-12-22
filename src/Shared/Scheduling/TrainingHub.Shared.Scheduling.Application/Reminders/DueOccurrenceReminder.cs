namespace TrainingHub.Shared.Scheduling.Application.Reminders;

/// <summary>
/// One reminder the ledger does not hold yet: a confirmed enrollment, and an occurrence of its
/// published session that starts within the lead time (ADR 0140).
/// </summary>
/// <param name="EnrollmentId">The enrollment whose holder would be reminded.</param>
/// <param name="TrainingSessionId">The session the occurrence belongs to.</param>
/// <param name="TrainingOccurrenceId">The occurrence that starts soon.</param>
/// <param name="TrainingId">The training the session delivers.</param>
/// <param name="TrainerId">The trainer who gives the session.</param>
/// <param name="ParticipantId">The account that holds the enrollment.</param>
/// <param name="StartsAt">When the occurrence starts.</param>
/// <param name="EnrolledAt">When the seat was taken.</param>
/// <param name="MovedAt">When the occurrence was last rescheduled, when it ever was.</param>
/// <param name="Declined">Whether the participant declined the occurrence, and is not expected there.</param>
public sealed record DueOccurrenceReminder(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    DateTimeOffset StartsAt,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? MovedAt,
    bool Declined = false);
