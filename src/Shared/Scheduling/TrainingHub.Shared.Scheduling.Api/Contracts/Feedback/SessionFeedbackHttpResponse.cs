namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>What can be read of a survey: its averages once it has closed with enough answers, and otherwise why not.</summary>
public sealed class SessionFeedbackHttpResponse
{
    /// <summary>
    /// <c>Open</c> while answers are accepted, <c>TooFewAnswers</c> when it closed with fewer than 5, or <c>Available</c>.
    /// </summary>
    public required string Availability { get; init; }

    /// <summary>When the survey closes, or closed.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>The average given to the content, out of 5, once available.</summary>
    public decimal? Content { get; init; }

    /// <summary>The average given to the trainer, out of 5, once available.</summary>
    public decimal? Trainer { get; init; }

    /// <summary>The average given to the organization, out of 5, once available.</summary>
    public decimal? Organization { get; init; }

    /// <summary>The average given to the recommendation, out of 5, once available.</summary>
    public decimal? Recommendation { get; init; }
}
