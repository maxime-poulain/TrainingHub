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
public sealed record TrainingSessionDto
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
    /// What a seat costs, or <see langword="null"/> while a draft has not said.
    /// </summary>
    public TrainingSessionPriceDto? Price { get; init; }

    /// <summary>
    /// The seats taken on site.
    /// </summary>
    public int OnsiteSeatsTaken { get; init; }

    /// <summary>
    /// The seats taken remotely.
    /// </summary>
    public int RemoteSeatsTaken { get; init; }

    /// <summary>
    /// Whether anybody ever enrolled. Once true it stays so, even after every seat was released,
    /// and the schedule, the delivery mode, the place, the enrollment period and the minimum no
    /// longer change.
    /// </summary>
    public bool HasEverHadAnEnrollment { get; init; }

    /// <summary>
    /// Whether the session was held to its minimum when its enrollment closed. A published session
    /// that is settled reached it; one below it was canceled (ADR 0121).
    /// </summary>
    public bool EnrollmentSettled { get; init; }

    /// <summary>
    /// Whether the session is kept for its participants after its training was withdrawn: it is
    /// delivered and takes no new participant (ADR 0118).
    /// </summary>
    public bool KeptForItsParticipants { get; init; }

    /// <summary>
    /// Why and when the session was canceled, or <see langword="null"/> while it is not — or when
    /// it was canceled before cancellations were recorded.
    /// </summary>
    public TrainingSessionCancellationDto? Cancellation { get; init; }

    /// <summary>The occurrences called off one by one, the earliest first (ADR 0194).</summary>
    public IReadOnlyList<CanceledOccurrenceDto> CanceledOccurrences { get; init; } = [];

    /// <summary>
    /// The session's concurrency token. The boundary publishes it as an <c>ETag</c> and never in
    /// a body (ADR 0010), and an edit sends it back in <c>If-Match</c>.
    /// </summary>
    public byte[] RowVersion { get; init; } = [];

    /// <summary>
    /// The seats held before enrollment opens for members of an earlier waiting list of the training
    /// (WAI-12). It names nobody.
    /// </summary>
    public int PrioritySeatsHeld { get; init; }

    /// <summary>
    /// Whether a replacement holds the session as it stands (SES-35). It says neither why nor who.
    /// </summary>
    public bool HeldByAReplacement { get; init; }

    /// <summary>Participants who reconfirmed the current first class, on the trainer's detail view.</summary>
    public int? ReconfirmedCount { get; init; }

    /// <summary>Current holders with no reply for this revision, on the trainer's detail view.</summary>
    public int? PendingCount { get; init; }

    /// <summary>The revision for counting replies on the detail view.</summary>
    public Guid FirstScheduleId { get; init; }
}
