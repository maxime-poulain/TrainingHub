namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>What a participant says of one subject.</summary>
public sealed class SubjectReviewHttpRequest
{
    /// <summary>The stars, from 1 to 5.</summary>
    public required int Stars { get; init; }

    /// <summary>A comment of 1,000 characters at most, or nothing. A blank comment is no comment.</summary>
    public string? Comment { get; init; }
}
