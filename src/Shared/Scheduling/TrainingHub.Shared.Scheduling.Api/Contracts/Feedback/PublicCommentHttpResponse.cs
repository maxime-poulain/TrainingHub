namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>A participant's comment, as anybody reads it: no name, date, session or stars come with it.</summary>
public sealed class PublicCommentHttpResponse
{
    /// <summary>Names this comment to whoever reports it. It says nothing of the answer it belongs to.</summary>
    public required Guid CommentId { get; init; }

    /// <summary>What the participant wrote, 1,000 characters at most.</summary>
    public required string Text { get; init; }
}
