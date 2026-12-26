namespace TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;

/// <summary>What can be read of a survey: its averages from the first answer, and never who gave them.</summary>
public sealed class SessionFeedbackHttpResponse
{
    /// <summary>When the survey stops accepting answers, or stopped.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>The average given to the trainer, out of 5, or <see langword="null"/> while nobody has answered.</summary>
    public decimal? Trainer { get; init; }

    /// <summary>The average given to the training, out of 5, or <see langword="null"/> while nobody has answered.</summary>
    public decimal? Training { get; init; }
}
