namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// A training session as the API publishes it to its trainer.
/// </summary>
/// <remarks>
/// The application layer's <c>TrainingSessionDto</c> is a read model shared by both stacks; this
/// is the contract callers depend on.
/// </remarks>
public sealed class TrainingSessionHttpResponse
{
    /// <summary>
    /// The identifier.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// The training the session delivers.
    /// </summary>
    public required Guid TrainingId { get; init; }

    /// <summary>
    /// Where the session stands: <c>Draft</c>, <c>Published</c> or <c>Canceled</c>.
    /// </summary>
    public required string Status { get; init; }

    /// <summary>
    /// The occurrences of the session, the earliest first.
    /// </summary>
    public required List<TrainingOccurrenceHttpResponse> Occurrences { get; init; }
}
