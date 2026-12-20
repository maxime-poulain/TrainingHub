using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>A whole-session seat reserved for one member. The invitation is staged only after eligibility is checked.</summary>
public sealed record SeatOfferedDomainEvent(
    TrainingSessionId TrainingSessionId,
    WaitingEntryId WaitingEntryId,
    UserId Member,
    EnrollmentPeriod AcceptancePeriod) : IDomainEvent;
