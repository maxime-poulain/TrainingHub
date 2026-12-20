namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// One move of an occurrence, as its trainer reads it back: from when, to when, why, and when it
/// was recorded.
/// </summary>
/// <remarks>
/// The note is the trainer's own and confidential: only that trainer reads a session.
/// </remarks>
public sealed class OccurrenceRescheduleDto
{
    /// <summary>
    /// The instant the occurrence started before the move.
    /// </summary>
    public DateTimeOffset PreviousStartsAt { get; init; }

    /// <summary>
    /// The instant the occurrence ended before the move.
    /// </summary>
    public DateTimeOffset PreviousEndsAt { get; init; }

    /// <summary>
    /// The instant the occurrence starts after the move.
    /// </summary>
    public DateTimeOffset StartsAt { get; init; }

    /// <summary>
    /// The instant the occurrence ends after the move.
    /// </summary>
    public DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// Why it moved: <c>Planned</c> or <c>Unforeseen</c>.
    /// </summary>
    public string Reason { get; init; } = null!;

    /// <summary>
    /// The instant the move was recorded.
    /// </summary>
    public DateTimeOffset RescheduledAt { get; init; }

    /// <summary>
    /// What was written about the move, or <see langword="null"/> when nothing was.
    /// </summary>
    public string? Note { get; init; }

    /// <summary>When the old appointment was postponed without a date, if it never began.</summary>
    public DateTimeOffset? PostponedAt { get; init; }
}
