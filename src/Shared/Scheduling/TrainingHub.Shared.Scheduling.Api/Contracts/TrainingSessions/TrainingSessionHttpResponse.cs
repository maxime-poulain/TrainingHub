namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// A training session as the API publishes it to its trainer.
/// </summary>
/// <remarks>
/// The application layer's <c>TrainingSessionDto</c> is a read model shared by both stacks; this
/// is the contract callers depend on. Its version is not a field: the read answers it as an
/// <c>ETag</c>, and an edit sends it back in <c>If-Match</c> (ADR 0010).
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

    /// <summary>
    /// How the session is delivered, or absent while a draft has not said.
    /// </summary>
    public TrainingSessionDeliveryHttpResponse? Delivery { get; init; }

    /// <summary>
    /// The instant enrollment opens, or absent while a draft has not said.
    /// </summary>
    public DateTimeOffset? EnrollmentOpensAt { get; init; }

    /// <summary>
    /// The instant enrollment closes, or absent while a draft has not said.
    /// </summary>
    public DateTimeOffset? EnrollmentClosesAt { get; init; }

    /// <summary>
    /// The number of participants below which the session is not worth delivering, or absent
    /// while the trainer has set none.
    /// </summary>
    public int? MinimumParticipants { get; init; }
}
