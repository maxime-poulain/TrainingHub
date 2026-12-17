using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>
/// Raised when a participant has given their seat back, by their own choice.
/// </summary>
/// <remarks>
/// Raised by <see cref="EnrollmentDomainService.Withdraw"/> alone. A seat given back because the
/// participant's account was erased raises nothing: the participant chose nothing, and the erasure is
/// a fact of its own. It travels outward as <c>ParticipantWithdrewIntegrationEvent</c>, and the
/// trainer's notice and the member's confirmation wait on it (ADR 0136).
/// <para>
/// It names the enrollment, the session, the member and the kind of seat, and nothing the session
/// holds: who the trainer is, when the session begins and how many seats are left are read from
/// the session by the handler that publishes the fact, in the same transaction.
/// </para>
/// </remarks>
/// <param name="EnrollmentId">The enrollment just withdrawn.</param>
/// <param name="TrainingSessionId">The session the seat is in.</param>
/// <param name="Participant">The member's account.</param>
/// <param name="Seat">The kind of seat: in the room, or in the remote room.</param>
public sealed record ParticipantWithdrewDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant,
    DeliveryChoice Seat) : IDomainEvent;
