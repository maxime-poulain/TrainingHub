using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.DomainEvents;

/// <summary>Rooms were closed for a period (ADR 0205).</summary>
/// <param name="RoomClosureId">The closure.</param>
/// <param name="Rooms">The rooms closed.</param>
/// <param name="Period">The days they are closed.</param>
public sealed record RoomClosureDeclaredDomainEvent(
    RoomClosureId RoomClosureId, ClosedRooms Rooms, ClosurePeriod Period) : IDomainEvent;
