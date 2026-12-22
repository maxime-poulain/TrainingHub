using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>Raised when a participant asked for a break, which changes nothing until it is approved (ADR 0199).</summary>
/// <param name="EnrollmentId">The enrollment, which stays confirmed.</param>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="Participant">The member's account.</param>
/// <param name="Break">What they asked for.</param>
public sealed record ParticipationBreakRequestedDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant,
    ParticipationBreak Break) : IDomainEvent;
