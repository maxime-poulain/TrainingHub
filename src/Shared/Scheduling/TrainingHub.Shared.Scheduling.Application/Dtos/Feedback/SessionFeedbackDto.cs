namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// What the trainer and the administration read of a survey: never how many answers it received.
/// </summary>
public sealed record SessionFeedbackDto
{
    /// <summary>Answers are still accepted.</summary>
    public const string Open = "Open";

    /// <summary>The survey closed with too few answers to show anything about them.</summary>
    public const string TooFewAnswers = "TooFewAnswers";

    /// <summary>The averages can be read.</summary>
    public const string Available = "Available";

    /// <summary>Whether the averages can be read, or why not: one of the three words above.</summary>
    public required string Availability { get; init; }

    /// <summary>When the survey closes, or closed.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>The average given to the content, once available.</summary>
    public decimal? Content { get; init; }

    /// <summary>The average given to the trainer, once available.</summary>
    public decimal? Trainer { get; init; }

    /// <summary>The average given to the organization, once available.</summary>
    public decimal? Organization { get; init; }

    /// <summary>The average given to the recommendation, once available.</summary>
    public decimal? Recommendation { get; init; }
}
