namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>A survey as the participant it invites reads it: while it is open, and afterward if they answered.</summary>
public sealed class FeedbackInvitationHttpResponse
{
    /// <summary>The first instant at which an answer is refused.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>Whether this enrollment has answered. They alone can read the answer back.</summary>
    public required bool Answered { get; init; }

    /// <summary>
    /// Whether they may write a comment beside their stars. They lose that right once the administration removed three
    /// of their answers.
    /// </summary>
    public required bool CanComment { get; init; }

    /// <summary>Whether the administration removed the answer. It can then be neither read back nor given again.</summary>
    public required bool Removed { get; init; }
}
