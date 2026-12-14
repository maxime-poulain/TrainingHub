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

    /// <summary>
    /// How the session is delivered, or <see langword="null"/> while a draft has not said.
    /// </summary>
    public TrainingSessionDeliveryDto? Delivery { get; init; }

    /// <summary>
    /// The instant enrollment opens, or <see langword="null"/> while a draft has not said.
    /// </summary>
    public DateTimeOffset? EnrollmentOpensAt { get; init; }

    /// <summary>
    /// The instant enrollment closes, or <see langword="null"/> while a draft has not said.
    /// </summary>
    public DateTimeOffset? EnrollmentClosesAt { get; init; }

    /// <summary>
    /// The number of participants below which the session is not worth delivering, or
    /// <see langword="null"/> while the trainer has set none.
    /// </summary>
    public int? MinimumParticipants { get; init; }

    /// <summary>
    /// The session's concurrency token. The boundary publishes it as an <c>ETag</c> and never in
    /// a body (ADR 0010), and an edit sends it back in <c>If-Match</c>.
    /// </summary>
    public byte[] RowVersion { get; init; } = [];
}
