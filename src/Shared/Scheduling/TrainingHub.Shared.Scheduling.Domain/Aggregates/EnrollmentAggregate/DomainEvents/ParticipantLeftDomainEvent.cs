using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>A participant permanently left a session after teaching began.</summary>
public sealed record ParticipantLeftDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant) : IDomainEvent;
