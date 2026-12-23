using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.DomainEvents;

/// <summary>A make-up went through a step the participant or the trainer has to hear of (ADR 0200).</summary>
/// <param name="MakeUpId">The make-up.</param>
/// <param name="EnrollmentId">The enrollment whose absence it makes up.</param>
/// <param name="TrainingId">The training of both classes.</param>
/// <param name="MissedSessionId">The session the class was missed in.</param>
/// <param name="Host">The class named, or lost, by this step.</param>
/// <param name="Dates">When the class was missed, and how long is left.</param>
/// <param name="Step">What happened.</param>
/// <param name="Seat">The seat held in that class, or <see langword="null"/> while none is.</param>
public sealed record MakeUpChangedDomainEvent(
    MakeUpId MakeUpId,
    EnrollmentId EnrollmentId,
    TrainingId TrainingId,
    TrainingSessionId MissedSessionId,
    HostClass? Host,
    MakeUpDates Dates,
    MakeUpStep Step,
    DeliveryChoice? Seat) : IDomainEvent;
