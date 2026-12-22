namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// One occurrence of a training session: a start and an end, as instants.
/// </summary>
/// <remarks>
/// An occurrence is asked for in Brussels local time and answered as two instants. The instant is
/// what the domain keeps, and it is the only form that still means one thing on the night the
/// clocks move; presenting it in a time zone is the reader's business.
/// </remarks>
public sealed class TrainingOccurrenceDto
{
    /// <summary>
    /// The identifier of the occurrence.
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>Whether the session owner is assigned to teach this occurrence.</summary>
    public bool AssignedToOwner { get; init; }

    /// <summary>The date shown is the missed slot until the principal sets a new one.</summary>
    public bool Postponed { get; init; }

    /// <summary>
    /// Since when the occurrence awaits a new date, or <see langword="null"/> while it has one
    /// (ADR 0186).
    /// </summary>
    public DateTimeOffset? PostponedAt { get; init; }

    /// <summary>
    /// The instant the occurrence starts.
    /// </summary>
    public DateTimeOffset StartsAt { get; init; }

    /// <summary>
    /// The instant the occurrence ends.
    /// </summary>
    public DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// The seats taken in the room for this occurrence (ADR 0142).
    /// </summary>
    public int OnsiteSeatsTaken { get; init; }

    /// <summary>
    /// The participants attending that occurrence remotely.
    /// </summary>
    public int RemoteSeatsTaken { get; init; }

    /// <summary>
    /// The moves this occurrence went through, oldest first. A move made before anybody enrolled
    /// is an ordinary edit and leaves none.
    /// </summary>
    public List<OccurrenceRescheduleDto> Reschedules { get; init; } = [];

    /// <summary>The places it was moved to, oldest first, the last one in force (ADR 0195).</summary>
    public IReadOnlyList<VenueChangeDto> VenueChanges { get; init; } = [];
}
