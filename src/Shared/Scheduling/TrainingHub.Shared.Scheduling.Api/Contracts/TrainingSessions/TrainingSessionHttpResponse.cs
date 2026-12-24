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

    /// <summary>
    /// What a seat costs, or absent while a draft has not said.
    /// </summary>
    public TrainingSessionPriceHttpResponse? Price { get; init; }

    /// <summary>
    /// The seats taken on site.
    /// </summary>
    public required int OnsiteSeatsTaken { get; init; }

    /// <summary>
    /// The seats taken remotely.
    /// </summary>
    public required int RemoteSeatsTaken { get; init; }

    /// <summary>
    /// Whether anybody ever enrolled. Once true it stays so, even after every seat was released,
    /// and the schedule, the delivery mode, the place, the enrollment period and the minimum no
    /// longer change.
    /// </summary>
    public required bool EnrollmentHasBegun { get; init; }

    /// <summary>
    /// Whether the session was held to its minimum when its enrollment closed. A published session
    /// that is settled reached it; one below it was canceled.
    /// </summary>
    public required bool EnrollmentSettled { get; init; }

    /// <summary>
    /// Whether the session is kept for its participants after its training was withdrawn: it is
    /// delivered and takes no new participant.
    /// </summary>
    public required bool KeptForItsParticipants { get; init; }

    /// <summary>
    /// Why and when the session was canceled, or absent while it is not.
    /// </summary>
    public TrainingSessionCancellationHttpResponse? Cancellation { get; init; }

    /// <summary>
    /// The occurrences called off one by one, the earliest first. They are no longer among
    /// <c>occurrences</c>, and the session goes on without them (ADR 0194).
    /// </summary>
    public required IReadOnlyList<CanceledOccurrenceHttpResponse> CanceledOccurrences { get; init; }

    /// <summary>
    /// The seats held before enrollment opens for members of an earlier waiting list of the training. It
    /// names nobody.
    /// </summary>
    public required int PrioritySeatsHeld { get; init; }

    /// <summary>
    /// Whether a replacement holds the session as it stands, at the instant of the read. While it does, no
    /// occurrence is planned, moved or removed, the delivery mode and the place are frozen, and the session
    /// does not return to draft. A recorded reschedule still depends on its own occurrence. It says neither
    /// why nor who.
    /// </summary>
    public required bool HeldByAReplacement { get; init; }

    /// <summary>Participants who reconfirmed the current first class, on the trainer's detail view.</summary>
    public int? ReconfirmedCount { get; init; }

    /// <summary>Current holders with no reply for this revision, on the trainer's detail view.</summary>
    public int? PendingCount { get; init; }
}
