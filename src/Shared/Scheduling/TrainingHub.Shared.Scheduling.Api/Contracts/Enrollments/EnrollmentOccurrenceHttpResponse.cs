namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// One occurrence of the session an enrollment is for, as its participant reads it: when it takes
/// place, the seat they hold for it, and until when that seat may still change (ADR 0142).
/// </summary>
public sealed class EnrollmentOccurrenceHttpResponse
{
    /// <summary>The occurrence, which the route that changes its seat names.</summary>
    public required Guid Id { get; init; }

    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The first start if the day was moved while under way, otherwise null.</summary>
    public DateTimeOffset? InterruptedStart { get; init; }

    /// <summary>
    /// The occurrence was postponed and a new date has yet to be confirmed: <c>startsAt</c> and
    /// <c>endsAt</c> then read its former slot, an appointment no longer.
    /// </summary>
    public bool Postponed { get; init; }

    /// <summary>Whether leaving now would release this occurrence's seat.</summary>
    public bool AffectedByDeparture { get; init; }

    /// <summary>When it ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>The seat the participant holds for it: <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string Seat { get; init; }

    /// <summary>
    /// The last instant the seat held for it may change: forty-eight hours before it starts, or its
    /// start for a seat in the room of an occurrence held elsewhere than the usual place.
    /// </summary>
    public required DateTimeOffset SeatChangesUntil { get; init; }

    /// <summary>Whether it is held elsewhere than the session's usual place.</summary>
    public bool VenueChanged { get; init; }

    /// <summary>Where it is held then, for a participant who holds a seat in the room for it.</summary>
    public SessionAccessHttpResponse? Access { get; init; }

    /// <summary>
    /// When it was to start when the participant enrolled, once it moved away from that slot; null
    /// while it is held when they agreed to.
    /// </summary>
    public DateTimeOffset? AgreedStart { get; init; }

    /// <summary>When it was to end then, with <c>agreedStart</c>.</summary>
    public DateTimeOffset? AgreedEnd { get; init; }

    /// <summary>
    /// Whether the participant may still decline its new start, keeping every other occurrence.
    /// They may until <c>startsAt</c>, and silence means they attend.
    /// </summary>
    public bool CanDecline { get; init; }

    /// <summary>
    /// When the participant declined it, or null. Their seat for it was given back, no attendance
    /// is expected, and its share of the price is due when the session ends.
    /// </summary>
    public DateTimeOffset? DeclinedAt { get; init; }

    /// <summary>
    /// Whether the participant misses it by agreement. They keep <c>seat</c>, which cannot change
    /// meanwhile, and are neither present nor absent.
    /// </summary>
    public bool OnBreak { get; init; }

    /// <summary>
    /// Whether a break requested now may cover it. The last class ahead never can: it is left to
    /// come back for. The participant's first class never can either.
    /// </summary>
    public bool CanTakeBreak { get; init; }

    /// <summary>Reported, Pending, Accepted, Rejected or null when no absence is declared.</summary>
    public string? AbsenceStatus { get; init; }
}
