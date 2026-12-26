namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>Whether the caller may answer surveys, and what counts against them now. Nothing that ended is in it.</summary>
public sealed class FeedbackRightHttpResponse
{
    /// <summary>Whether an answer is accepted, with stars or with words.</summary>
    public required bool CanAnswer { get; init; }

    /// <summary>
    /// The first instant at which an answer is accepted again, or <see langword="null"/> when the caller may answer now.
    /// </summary>
    public required DateTimeOffset? SuspendedUntil { get; init; }

    /// <summary>The active warnings, at most three, the first to end first.</summary>
    public required IReadOnlyList<ActiveWarningHttpResponse> ActiveWarnings { get; init; }
}
