namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// When one occurrence of a session takes place, and nothing of its history: what a visitor and a
/// participant read, where the trainer reads <see cref="TrainingOccurrenceDto"/>.
/// </summary>
public sealed class SessionOccurrenceDto
{
    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// The occurrence was postponed and a new date has yet to be confirmed: the slot read here is
    /// its former one, an appointment no longer (ADR 0186).
    /// </summary>
    public bool Postponed { get; init; }

    /// <summary>
    /// The city it is held in when that is not the session's usual place, or <see langword="null"/>
    /// (ADR 0195). Never the street: an offer gives no address away.
    /// </summary>
    public string? MovedToCity { get; init; }

    /// <summary>What the other place is called, when the occurrence moved to one that has a name.</summary>
    public string? MovedToVenue { get; init; }
}
