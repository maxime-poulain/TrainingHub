namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// The session an enrollment is for, as its participant reads it, within
/// <see cref="EnrollmentHttpResponse"/> (ADR 0128).
/// </summary>
public sealed class EnrollmentSessionHttpResponse
{
    /// <summary>The session.</summary>
    public required Guid Id { get; init; }

    /// <summary>The training the session delivers, to open in the catalog.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>
    /// The training's title as the catalog states it now, or <see langword="null"/> when the
    /// training no longer exists. The title the participant enrolled under is
    /// <see cref="EnrollmentHttpResponse.AgreedTitle"/>.
    /// </summary>
    public string? TrainingTitle { get; init; }

    /// <summary>
    /// Whether the training is on offer now, so that its sheet opens in the catalog: published,
    /// and offered by a trainer who is not suspended. A training withdrawn, withheld or deleted
    /// since is not, and nothing links to it (ADR 0185).
    /// </summary>
    public required bool TrainingIsOnOffer { get; init; }

    /// <summary>
    /// Whether the administration withholds the training now. It says nothing of the session,
    /// whose own status reads apart, and never why: the reason is the training's owner's to read
    /// (ADR 0187).
    /// </summary>
    public required bool TrainingIsWithheld { get; init; }

    /// <summary>Where the session stands: <c>Published</c> or <c>Canceled</c>.</summary>
    public required string Status { get; init; }

    /// <summary>
    /// Why the session was canceled, or <see langword="null"/> while it was not:
    /// <c>TrainerUnavailable</c>, <c>VenueUnavailable</c>, <c>InsufficientDemand</c>, <c>Other</c>,
    /// <c>TrainingWithdrawn</c>, <c>TrainerWithdrawn</c> or <c>BelowMinimum</c>.
    /// </summary>
    public string? CancellationCause { get; init; }

    /// <summary>How the session is delivered: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.</summary>
    public string? Mode { get; init; }

    /// <summary>The city of the place, when the session has one.</summary>
    public string? City { get; init; }

    /// <summary>
    /// The session's occurrences, the earliest first, each with the seat the participant holds for
    /// it (ADR 0142).
    /// </summary>
    public required IReadOnlyList<EnrollmentOccurrenceHttpResponse> Occurrences { get; init; }

    /// <summary>
    /// The occurrences called off since the participant enrolled, the earliest first. The others go
    /// on, and the share of the price of these is owed when the session ends (ADR 0194).
    /// </summary>
    public required IReadOnlyList<EnrollmentCanceledOccurrenceHttpResponse> CanceledOccurrences { get; init; }

    /// <summary>
    /// How the enrollment's holder gets in from the seats they hold — the place, the remote room,
    /// or both when they hold one on some days and the other on others — or <see langword="null"/>
    /// when they no longer take part (ADR 0138).
    /// </summary>
    public SessionAccessHttpResponse? Access { get; init; }
}
