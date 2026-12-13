namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// A training session as its trainer reads it: what it delivers, where it stands and when it
/// takes place.
/// </summary>
/// <remarks>
/// The read model both stacks answer. The layered service maps it from the aggregate, the CQRS
/// query projects it from the columns, and the HTTP boundary turns it into its own contract. It
/// carries the session's trainer nowhere: only that trainer can read it, so the answer would
/// repeat the caller to the caller.
/// </remarks>
public sealed class TrainingSessionDto
{
    /// <summary>
    /// The identifier of the session.
    /// </summary>
    public Guid Id { get; init; }

    /// <summary>
    /// The training the session delivers.
    /// </summary>
    public Guid TrainingId { get; init; }

    /// <summary>
    /// The name of the session's status, one of the closed set the domain declares.
    /// </summary>
    public string Status { get; init; } = null!;

    /// <summary>
    /// The occurrences of the session, the earliest first.
    /// </summary>
    public List<TrainingOccurrenceDto> Occurrences { get; init; } = [];
}
