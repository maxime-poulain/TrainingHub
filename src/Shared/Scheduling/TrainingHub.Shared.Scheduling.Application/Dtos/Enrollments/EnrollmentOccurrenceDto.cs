using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// One occurrence of a session as a participant reads it: when it takes place, the seat they hold
/// for it, and until when that seat may still change (ADR 0142).
/// </summary>
/// <remarks>
/// A record, because the seat is the enrollment's and joins the occurrence after the session's own
/// facts were read.
/// </remarks>
public sealed record EnrollmentOccurrenceDto
{
    /// <summary>The occurrence.</summary>
    public required Guid Id { get; init; }

    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The first start if the occurrence was moved while under way, otherwise null.</summary>
    public DateTimeOffset? InterruptedStart { get; init; }

    /// <summary>
    /// The occurrence was postponed and a new date has yet to be confirmed: the slot read here is
    /// its former one, an appointment no longer (ADR 0186).
    /// </summary>
    public bool Postponed { get; init; }

    /// <summary>Whether leaving now would release this occurrence's seat.</summary>
    public bool AffectedByDeparture { get; init; }

    internal bool NeedsReplacement { get; init; }

    /// <summary>When it ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// The seat the participant holds for it, <c>Onsite</c> or <c>Remote</c>; <see langword="null"/>
    /// only on the way, between the read of the session and the read of its enrollment.
    /// </summary>
    public string? Seat { get; init; }

    /// <summary>
    /// The last instant the seat held for it may change: the notice the session owes its trainer,
    /// counted back from the start.
    /// </summary>
    public DateTimeOffset SeatChangesUntil => (InterruptedStart ?? StartsAt)
        - (VenueChanged && Seat != DeliveryChoice.Remote.Name ? TimeSpan.Zero : TrainingSession.SeatChangeNotice);

    /// <summary>Whether it is held elsewhere than the session's usual place (ADR 0195).</summary>
    public bool VenueChanged { get; init; }

    /// <summary>
    /// Where it is held then, for a holder who takes part and holds a seat in the room for it, or
    /// <see langword="null"/>.
    /// </summary>
    public SessionAccessDto? Access { get; init; }

    /// <summary>
    /// When it was to start when the participant enrolled, once it moved away from that slot, or
    /// <see langword="null"/> while it is held when they agreed to.
    /// </summary>
    public DateTimeOffset? AgreedStart { get; init; }

    /// <summary>When it was to end then, with <see cref="AgreedStart"/>.</summary>
    public DateTimeOffset? AgreedEnd { get; init; }

    /// <summary>Whether the participant may still decline its new start, until that start (ADR 0196).</summary>
    public bool CanDecline { get; init; }

    /// <summary>When the participant declined it, which gave their seat for it back, or <see langword="null"/>.</summary>
    public DateTimeOffset? DeclinedAt { get; init; }

    /// <summary>
    /// Whether the participant misses it by agreement. They keep <see cref="Seat"/> and are not
    /// expected, so no attendance is recorded and no reminder is sent (ADR 0199).
    /// </summary>
    public bool OnBreak { get; init; }

    /// <summary>Whether a break asked for now may cover it (ADR 0199).</summary>
    public bool CanTakeBreak { get; init; }

    internal OccurrenceSchedule? Schedule { get; init; }

    internal IReadOnlyCollection<OccurrenceReschedule> Moves { get; init; } = [];

    /// <summary>Reported, Pending, Accepted, Rejected or null when no absence is declared.</summary>
    public string? AbsenceStatus { get; init; }
}
