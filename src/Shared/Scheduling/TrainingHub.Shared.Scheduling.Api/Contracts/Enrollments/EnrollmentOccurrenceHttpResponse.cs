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
    /// The last instant the seat held for it may change: forty-eight hours before it starts.
    /// </summary>
    public required DateTimeOffset SeatChangesUntil { get; init; }

    /// <summary>Reported, Pending, Accepted, Rejected or null when no absence is declared.</summary>
    public string? AbsenceStatus { get; init; }
}
