namespace TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;

/// <summary>
/// What a recorded search answers to the administrator who made it. No other response names the author of a comment.
/// </summary>
public sealed class FoundAuthorHttpResponse
{
    /// <summary>The identifier of the member who wrote the removed comment.</summary>
    public required Guid MemberId { get; init; }
}
