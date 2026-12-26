namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>A survey as the participant it invites reads it: while it is open, and afterward if they answered.</summary>
public sealed class FeedbackInvitationHttpResponse
{
    /// <summary>The first instant at which an answer is refused.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>Whether this enrollment has answered. They alone can read the answer back.</summary>
    public required bool Answered { get; init; }

    /// <summary>
    /// Whether they may answer, with stars or with words. <see langword="false"/> while their right to answer is suspended,
    /// and no answer is accepted then.
    /// </summary>
    public required bool CanComment { get; init; }

    /// <summary>
    /// The first instant at which they may answer again, or <see langword="null"/> without a suspension.
    /// </summary>
    public required DateTimeOffset? SuspendedUntil { get; init; }

    /// <summary>Whether the administration removed the answer. It can then be neither read back nor given again.</summary>
    public required bool Removed { get; init; }
}
