using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>
/// Raised when a participant has declined one occurrence moved since they enrolled, keeping their
/// enrollment for the others (ADR 0196).
/// </summary>
/// <param name="EnrollmentId">The enrollment, which goes on.</param>
/// <param name="TrainingSessionId">The session the occurrence belongs to.</param>
/// <param name="Participant">The member's account.</param>
/// <param name="Declined">The occurrence, the start declined and when.</param>
public sealed record ParticipantDeclinedOccurrenceDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant,
    DeclinedOccurrence Declined) : IDomainEvent;
