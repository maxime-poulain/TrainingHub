using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// Raised when the remote room of a published session changed after somebody enrolled: its
/// address, or what to know before joining it.
/// </summary>
/// <remarks>
/// Raised by <see cref="TrainingSession.ChangeDelivery"/>. The remote room is the one part of a
/// delivery that can still change once a seat is taken, since the mode and the place are frozen
/// then. Before the first seat, there is nobody to tell. It travels outward as
/// <c>TrainingSessionRemoteAccessChangedIntegrationEvent</c>, and the participants in the remote
/// room are told (ADR 0139).
/// <para>
/// It carries no address and no instructions. The notice reads the remote room in force when it is
/// sent, so two changes made close together never send the earlier one, and no outbox row holds a
/// meeting's address (ADR 0139).
/// </para>
/// </remarks>
/// <param name="TrainingSessionId">The session whose remote room changed.</param>
/// <param name="TrainingId">The training the session delivers.</param>
public sealed record RemoteAccessChangedDomainEvent(
    TrainingSessionId TrainingSessionId,
    TrainingId TrainingId) : IDomainEvent;
