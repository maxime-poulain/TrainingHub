using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// What a participant reads of the session an enrollment is for: which training, when, how and
/// where, and whether it still takes place (ADR 0128).
/// </summary>
/// <remarks>
/// A record, because the title is the Catalog's and joins it after the session's own facts were
/// read. Nothing only the trainer reads, and nothing only a confirmed participant needs on the day
/// — the street and how to get in come with the confirmation, not with the list.
/// </remarks>
public sealed record EnrollmentSessionDto
{
    /// <summary>The session.</summary>
    public required Guid Id { get; init; }

    /// <summary>The training the session delivers.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>
    /// The training's title as the Catalog states it when read, or <see langword="null"/> when the
    /// training no longer exists.
    /// </summary>
    public string? TrainingTitle { get; init; }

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

    /// <summary>The session's occurrences, the earliest first.</summary>
    public required IReadOnlyList<SessionOccurrenceDto> Occurrences { get; init; }
}
