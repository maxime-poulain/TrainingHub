namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// Whether the caller may answer surveys, and what counts against them. Nobody else reads it (ADR 0225).
/// </summary>
/// <param name="CanAnswer">Whether an answer is accepted now, stars and comments alike.</param>
/// <param name="SuspendedUntil">
/// The first instant at which answers are accepted again, or <see langword="null"/> when they are now.
/// </param>
/// <param name="ActiveWarnings">The warnings that still count, the first to end first.</param>
public sealed record FeedbackRightDto(
    bool CanAnswer, DateTimeOffset? SuspendedUntil, IReadOnlyList<ActiveWarningDto> ActiveWarnings);

/// <summary>
/// A warning that still counts, without the words removed and without a name.
/// </summary>
/// <param name="DecidedAt">When an administrator removed the answer.</param>
/// <param name="EndsAt">The first instant at which the warning no longer counts.</param>
/// <param name="Ground">Why the comment was reported.</param>
public sealed record ActiveWarningDto(DateTimeOffset DecidedAt, DateTimeOffset EndsAt, string Ground);
