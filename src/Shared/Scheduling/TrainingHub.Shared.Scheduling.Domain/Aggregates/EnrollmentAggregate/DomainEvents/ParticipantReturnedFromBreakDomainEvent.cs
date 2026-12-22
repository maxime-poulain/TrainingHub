using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>Raised when a participant came back before the end of their break (ADR 0199).</summary>
/// <param name="EnrollmentId">The enrollment.</param>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="Participant">The member's account.</param>
/// <param name="Break">The break, with the occurrences it gave back.</param>
public sealed record ParticipantReturnedFromBreakDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant,
    ParticipationBreak Break) : IDomainEvent;
