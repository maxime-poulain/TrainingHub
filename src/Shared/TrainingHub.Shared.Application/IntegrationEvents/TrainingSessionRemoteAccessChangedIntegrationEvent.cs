namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// The remote room of a published session changed after somebody enrolled — the fact, as Scheduling
/// publishes it to consumers outside the transaction that changed it.
/// </summary>
/// <remarks>
/// Staged in Scheduling's own outbox by the save that changed the delivery (ADR 0132). The
/// participants in the remote room are told (ADR 0139).
/// <para>
/// It names the session and nothing of the room: no address, no instructions. The notice reads the
/// room in force when it is sent, as it reads who to tell and where to write (ADR 0056), so a second
/// change made meanwhile is the one announced, and no outbox row keeps a meeting's address.
/// </para>
/// </remarks>
/// <param name="TrainingSessionId">The session whose remote room changed.</param>
/// <param name="TrainingId">The training the session delivers.</param>
public sealed record TrainingSessionRemoteAccessChangedIntegrationEvent(
    Guid TrainingSessionId,
    Guid TrainingId) : IntegrationEvent;
