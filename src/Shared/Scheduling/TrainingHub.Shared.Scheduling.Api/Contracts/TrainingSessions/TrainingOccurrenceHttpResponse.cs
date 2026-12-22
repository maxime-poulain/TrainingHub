namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// One occurrence of a training session as the API publishes it.
/// </summary>
/// <remarks>
/// Asked for in Brussels local time, answered as two instants: an instant is the only form that
/// still means one thing on the night the clocks move, and presenting it in a time zone is the
/// reader's business.
/// </remarks>
public sealed class TrainingOccurrenceHttpResponse
{
    /// <summary>
    /// The identifier.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>Whether the session owner is assigned to teach this occurrence.</summary>
    public required bool AssignedToOwner { get; init; }

    /// <summary>The date shown is the missed slot until the principal sets a new one.</summary>
    public required bool Postponed { get; init; }

    /// <summary>Since when the occurrence awaits a new date, or <see langword="null"/> while it has one.</summary>
    public DateTimeOffset? PostponedAt { get; init; }

    /// <summary>
    /// The instant the occurrence starts.
    /// </summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>
    /// The instant the occurrence ends.
    /// </summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// The seats taken in the room that day, the count the room's capacity is held against
    /// (ADR 0142).
    /// </summary>
    public required int OnsiteSeatsTaken { get; init; }

    /// <summary>
    /// The participants following that day remotely.
    /// </summary>
    public required int RemoteSeatsTaken { get; init; }

    /// <summary>
    /// The moves the occurrence went through, oldest first; empty when it never moved after
    /// somebody enrolled.
    /// </summary>
    public required List<OccurrenceRescheduleHttpResponse> Reschedules { get; init; }

    /// <summary>
    /// The places the occurrence was moved to, oldest first and the last one in force; empty while it
    /// is held in the session's usual place.
    /// </summary>
    public required List<VenueChangeHttpResponse> VenueChanges { get; init; }
}
