namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>An open survey, as the participant it invites reads it.</summary>
public sealed class FeedbackInvitationHttpResponse
{
    /// <summary>The first instant at which an answer is refused.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>Whether this enrollment has answered. The answer itself cannot be read back.</summary>
    public required bool Answered { get; init; }
}
