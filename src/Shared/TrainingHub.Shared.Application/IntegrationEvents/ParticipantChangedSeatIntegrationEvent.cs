namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A participant changed the seat they hold for one occurrence of a training session — the fact,
/// as Scheduling publishes it to consumers outside the transaction that changed the seat.
/// </summary>
/// <remarks>
/// Staged in Scheduling's own outbox by the save that changed the seat (ADR 0132). The trainer is
/// told, and the member is sent a confirmation (ADR 0143).
/// <para>
/// It carries the occurrence and the room's seats on that occurrence as they stood once the change
/// was made, because that is what the trainer is told and nothing later can recover it. It carries
/// no name and no address: those are read where each notice is sent, as every address is
/// (ADR 0056).
/// </para>
/// </remarks>
/// <param name="EnrollmentId">The enrollment.</param>
/// <param name="TrainingSessionId">The session the seat is in.</param>
/// <param name="TrainingOccurrenceId">The occurrence the seat changed for.</param>
/// <param name="TrainingId">The training the session is planned for.</param>
/// <param name="TrainerId">The catalog trainer who delivers it (ADR 0120).</param>
/// <param name="ParticipantId">The member's account.</param>
/// <param name="PreviousSeat">The kind of seat held for that occurrence until then, <c>Onsite</c> or <c>Remote</c>.</param>
/// <param name="Seat">The kind of seat held for that occurrence since, <c>Onsite</c> or <c>Remote</c>.</param>
/// <param name="RoomSeatsTaken">How many seats of the room are taken on that occurrence once the change was made.</param>
/// <param name="RoomSeats">How many seats the room offers.</param>
/// <param name="StartsAt">When the occurrence begins.</param>
/// <param name="EndsAt">When the occurrence ends.</param>
/// <param name="ChangedAt">When the change was made.</param>
public sealed record ParticipantChangedSeatIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    string PreviousSeat,
    string Seat,
    int RoomSeatsTaken,
    int RoomSeats,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset ChangedAt) : IntegrationEvent;
