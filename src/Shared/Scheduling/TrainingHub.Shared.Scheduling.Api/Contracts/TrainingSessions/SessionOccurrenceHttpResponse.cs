namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// When one occurrence of a session takes place, as a visitor and a participant read it.
/// </summary>
public sealed class SessionOccurrenceHttpResponse
{
    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// The occurrence was postponed and a new date has yet to be confirmed: <c>startsAt</c> and
    /// <c>endsAt</c> then read its former slot, an appointment no longer.
    /// </summary>
    public bool Postponed { get; init; }

    /// <summary>The city it is held in when that is not the session's usual place, otherwise null.</summary>
    public string? MovedToCity { get; init; }

    /// <summary>What the other place is called, when the occurrence moved to one that has a name.</summary>
    public string? MovedToVenue { get; init; }
}
