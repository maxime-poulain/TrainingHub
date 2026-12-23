namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A request to make up a missed class went one step further (ADR 0200).
/// </summary>
/// <remarks>
/// Scheduling stages it with the save that took the step. It says when the classes are and never where:
/// the way in is read by the participant alone, from their enrollment.
/// </remarks>
/// <param name="MakeUpId">The make-up.</param>
/// <param name="EnrollmentId">The participant's enrollment, whose page shows it.</param>
/// <param name="TrainingId">The training whose title identifies both classes.</param>
/// <param name="ParticipantId">The member's account.</param>
/// <param name="TrainerId">The trainer who answers.</param>
/// <param name="Step">Requested, Proposed, Refused, Booked, Canceled, Moved or Reopened.</param>
/// <param name="MissedStart">When the missed class started.</param>
/// <param name="HostStart">When the class named, or lost, by this step starts.</param>
/// <param name="ConfirmBy">When the proposal expires, for a proposal.</param>
/// <param name="ClosesAt">The last start a make-up class may have.</param>
/// <param name="Seat">
/// The kind of seat held in that class, <c>Onsite</c> or <c>Remote</c>, or <see langword="null"/> when none is. A fact
/// stored before it was told has none either.
/// </param>
public sealed record MakeUpChangedIntegrationEvent(
    Guid MakeUpId,
    Guid EnrollmentId,
    Guid TrainingId,
    Guid ParticipantId,
    Guid TrainerId,
    string Step,
    DateTimeOffset MissedStart,
    DateTimeOffset? HostStart,
    DateTimeOffset? ConfirmBy,
    DateTimeOffset ClosesAt,
    string? Seat = null) : IntegrationEvent;
