using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>Raised when the responsible trainer approved or refused a break (ADR 0199).</summary>
/// <param name="EnrollmentId">The enrollment, which stays confirmed either way.</param>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="Participant">The member's account.</param>
/// <param name="Break">The break with its answer.</param>
public sealed record ParticipationBreakDecidedDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant,
    ParticipationBreak Break) : IDomainEvent;
