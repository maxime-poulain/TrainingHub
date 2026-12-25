namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>The answer a participant gave to the survey of their session, which only they can read back.</summary>
public sealed class FeedbackAnswerHttpResponse
{
    /// <summary>What they said of the trainer.</summary>
    public required SubjectReviewHttpResponse Trainer { get; init; }

    /// <summary>What they said of the training.</summary>
    public required SubjectReviewHttpResponse Training { get; init; }

    /// <summary>The first instant at which a change is refused.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>Whether the answer may still be changed. It may be deleted at any time.</summary>
    public required bool CanChange { get; init; }
}
