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

    /// <summary>
    /// The instant the occurrence starts.
    /// </summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>
    /// The instant the occurrence ends.
    /// </summary>
    public required DateTimeOffset EndsAt { get; init; }
}
