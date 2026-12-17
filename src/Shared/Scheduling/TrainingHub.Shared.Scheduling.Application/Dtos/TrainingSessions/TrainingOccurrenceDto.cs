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

    /// <summary>
    /// The instant the occurrence starts.
    /// </summary>
    public DateTimeOffset StartsAt { get; init; }

    /// <summary>
    /// The instant the occurrence ends.
    /// </summary>
    public DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// The seats taken in the room that day, which is the count the room's capacity is held
    /// against (ADR 0142).
    /// </summary>
    public int OnsiteSeatsTaken { get; init; }

    /// <summary>
    /// The participants following that day remotely.
    /// </summary>
    public int RemoteSeatsTaken { get; init; }

    /// <summary>
    /// The moves this occurrence went through, oldest first. A move made before anybody enrolled
    /// is an ordinary edit and leaves none.
    /// </summary>
    public List<OccurrenceRescheduleDto> Reschedules { get; init; } = [];
}
