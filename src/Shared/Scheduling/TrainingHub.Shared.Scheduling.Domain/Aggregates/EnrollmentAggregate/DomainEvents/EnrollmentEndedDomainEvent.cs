using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>
/// An enrollment no longer holds a seat, whoever ended it: its participant, the trainer or the
/// cancellation of its session (ADR 0200). An erased account's seat is announced to nobody (ADR 0136).
/// </summary>
/// <param name="EnrollmentId">The enrollment.</param>
public sealed record EnrollmentEndedDomainEvent(EnrollmentId EnrollmentId) : IDomainEvent;
