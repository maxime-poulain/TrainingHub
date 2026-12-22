namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// What a participant reads of the session an enrollment is for: which training, when, how and
/// where, and whether it still takes place (ADR 0128).
/// </summary>
/// <remarks>
/// A record, because the title is the Catalog's and joins it, with whether the training is still on
/// offer or withheld, after the session's own facts were read. Nothing only the trainer reads. How
/// to get in is read too, and only by the holder of a confirmed enrollment, for the seats they hold
/// over the occurrences (ADR 0138, ADR 0142): the join that sets <see cref="Access"/> is the one
/// place that decides it.
/// </remarks>
public sealed record EnrollmentSessionDto
{
    /// <summary>The session.</summary>
    public required Guid Id { get; init; }

    /// <summary>Identifies the contact for a refused enrollment.</summary>
    public Guid TrainerId { get; init; }

    /// <summary>The training the session delivers.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>When enrollment opens, absent when the session no longer accepts new participants.</summary>
    internal DateTimeOffset? OpensAt { get; init; }

    /// <summary>When enrollment closes.</summary>
    internal DateTimeOffset? ClosesAt { get; init; }

    /// <summary>
    /// The training's title as the Catalog states it when read, or <see langword="null"/> when the
    /// training no longer exists. The title the participant enrolled under is the enrollment's own
    /// (ADR 0185).
    /// </summary>
    public string? TrainingTitle { get; init; }

    /// <summary>
    /// Whether the training is on offer when read: published, and offered by a trainer who is not
    /// suspended. Anybody can open its sheet in the catalog then, and nobody otherwise (ADR 0185).
    /// </summary>
    public bool TrainingIsOnOffer { get; init; }

    /// <summary>
    /// Whether the administration withholds the training when read. The participant is told that
    /// it is, and never why (ADR 0187).
    /// </summary>
    public bool TrainingIsWithheld { get; init; }

    /// <summary>Where the session stands: <c>Published</c> or <c>Canceled</c>.</summary>
    public required string Status { get; init; }

    /// <summary>
    /// Why the session was canceled, as participants are told it, or <see langword="null"/> while it
    /// was not. Never the trainer's confidential note.
    /// </summary>
    public string? CancellationCause { get; init; }

    /// <summary>How the session is delivered: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.</summary>
    public string? Mode { get; init; }

    /// <summary>The city of the place, when the session has one.</summary>
    public string? City { get; init; }

    /// <summary>
    /// The session's occurrences, the earliest first, each with the seat the enrollment's holder
    /// has for it (ADR 0142).
    /// </summary>
    public required IReadOnlyList<EnrollmentOccurrenceDto> Occurrences { get; init; }

    /// <summary>
    /// The occurrences called off since the participant enrolled, the earliest first (ADR 0194).
    /// </summary>
    public IReadOnlyList<EnrollmentCanceledOccurrenceDto> CanceledOccurrences { get; init; } = [];

    /// <summary>
    /// How the enrollment's holder gets in from the seats they hold, or <see langword="null"/> when
    /// they no longer take part (ADR 0138): the place, the remote room, or both for a participant
    /// who follows some occurrences in the room and others remotely.
    /// </summary>
    public SessionAccessDto? Access { get; init; }

    /// <summary>
    /// What the session gives every kind of seat, as read before the enrollment is known.
    /// </summary>
    /// <remarks>
    /// Internal, so that no stack can publish it: the join narrows it to <see cref="Access"/> for
    /// the enrollment it reads, then drops it.
    /// </remarks>
    internal SessionAccessDto? EveryAccess { get; init; }

    /// <summary>The current first class revision.</summary>
    public Guid FirstScheduleId { get; init; }
}
