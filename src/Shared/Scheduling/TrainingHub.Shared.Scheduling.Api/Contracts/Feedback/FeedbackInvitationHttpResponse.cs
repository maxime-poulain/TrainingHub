namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>A survey as the participant it invites reads it: while it is open, and afterward if they answered.</summary>
public sealed class FeedbackInvitationHttpResponse
{
    /// <summary>The first instant at which an answer is refused.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>Whether this enrollment has answered. They alone can read the answer back.</summary>
    public required bool Answered { get; init; }
}
