using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>
/// Raised when a participant has changed the seat they hold for one occurrence.
/// </summary>
/// <remarks>
/// Raised by <see cref="EnrollmentDomainService.ChangeSeat"/> alone, and only when a change was
/// recorded: asking for the seat already held raises nothing, because nothing happened. It travels
/// outward as <c>ParticipantChangedSeatIntegrationEvent</c>, and the trainer's notice and the
/// member's confirmation wait on it (ADR 0143).
/// <para>
/// It names the enrollment, the session, the member and the change as the enrollment keeps it — the
/// occurrence, both seats and the instant — and nothing the session holds: who the trainer is, when
/// that occurrence takes place and how full the room is for that occurrence are read from the session by the handler
/// that publishes the fact, in the same transaction.
/// </para>
/// </remarks>
/// <param name="EnrollmentId">The enrollment whose seat changed.</param>
/// <param name="TrainingSessionId">The session the seat is in.</param>
/// <param name="Participant">The member's account.</param>
/// <param name="Change">The change recorded: the occurrence, the seat left, the seat taken and when.</param>
public sealed record ParticipantChangedSeatDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant,
    OccurrenceSeatChange Change) : IDomainEvent;
