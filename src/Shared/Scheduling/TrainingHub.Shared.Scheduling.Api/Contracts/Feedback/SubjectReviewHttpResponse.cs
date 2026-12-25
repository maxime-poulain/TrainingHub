namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>What a participant said of one subject.</summary>
public sealed class SubjectReviewHttpResponse
{
    /// <summary>The stars, from 1 to 5.</summary>
    public required int Stars { get; init; }

    /// <summary>The comment, or <see langword="null"/> when none was written.</summary>
    public string? Comment { get; init; }
}
