namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// What the two facts about a member's seat have in common: a seat taken, or given back by its
/// participant (ADR 0136).
/// </summary>
/// <remarks>
/// It lets the notices read both facts the same way. Each fact stays a type of its own, with its
/// own name on the wire and its own consumers (ADR 0102). A seat changed for one occurrence is a
/// fact of another shape — two seats, one day and the room — and does not carry it (ADR 0143).
/// </remarks>
public interface IParticipantSeatFact
{
    /// <summary>The enrollment.</summary>
    Guid EnrollmentId { get; }

    /// <summary>The training the session is planned for.</summary>
    Guid TrainingId { get; }

    /// <summary>The catalog trainer who delivers it.</summary>
    Guid TrainerId { get; }

    /// <summary>The member's account.</summary>
    Guid ParticipantId { get; }

    /// <summary>The kind of seat, <c>Onsite</c> or <c>Remote</c>.</summary>
    string Seat { get; }

    /// <summary>How many seats of that kind are taken once the change was made.</summary>
    int SeatsTaken { get; }

    /// <summary>
    /// How many seats the room offers, or <see langword="null"/> for a remote seat, which no
    /// capacity bounds.
    /// </summary>
    int? Seats { get; }

    /// <summary>
    /// When the session's first scheduled occurrence begins, or <see langword="null"/> while every
    /// occurrence awaits a new date.
    /// </summary>
    DateTimeOffset? StartsAt { get; }
}
