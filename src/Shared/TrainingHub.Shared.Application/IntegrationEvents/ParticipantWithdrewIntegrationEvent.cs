namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A participant gave their seat in a training session back, by their own choice — the fact, as
/// Scheduling publishes it to consumers outside the transaction that withdrew them.
/// </summary>
/// <remarks>
/// Staged in Scheduling's own outbox by the save that changed the seat (ADR 0132). The trainer is
/// told, and the member is sent a confirmation (ADR 0136).
/// <para>
/// It carries the seats as they stood once the change was made, because that is what the trainer
/// is told and nothing later can recover it. It carries no name and no address: those are read
/// where each notice is sent, as every address is (ADR 0056).
/// </para>
/// </remarks>
/// <param name="EnrollmentId">The enrollment.</param>
/// <param name="TrainingSessionId">The session the seat is in.</param>
/// <param name="TrainingId">The training the session is planned for.</param>
/// <param name="TrainerId">The catalog trainer who delivers it (ADR 0120).</param>
/// <param name="ParticipantId">The member's account.</param>
/// <param name="Seat">The kind of seat, <c>Onsite</c> or <c>Remote</c>.</param>
/// <param name="SeatsTaken">How many seats of that kind are taken once the change was made.</param>
/// <param name="Seats">
/// How many seats the room offers, or <see langword="null"/> for a remote seat, which no capacity
/// bounds.
/// </param>
/// <param name="StartsAt">
/// When the session's first scheduled occurrence begins, or <see langword="null"/> while every
/// occurrence awaits a new date (ADR 0186).
/// </param>
public sealed record ParticipantWithdrewIntegrationEvent(
    Guid EnrollmentId,
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid TrainerId,
    Guid ParticipantId,
    string Seat,
    int SeatsTaken,
    int? Seats,
    DateTimeOffset? StartsAt) : IntegrationEvent, IParticipantSeatFact;
