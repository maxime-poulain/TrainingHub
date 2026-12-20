namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>A committed reservation. The consumer must recheck the entry before each delivery.</summary>
public sealed record SeatOfferedIntegrationEvent(
    Guid TrainingSessionId,
    Guid WaitingEntryId,
    Guid MemberId) : IntegrationEvent;
