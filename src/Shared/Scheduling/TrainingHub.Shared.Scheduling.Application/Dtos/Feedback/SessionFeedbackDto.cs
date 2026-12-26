namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// What the trainer and the administration read of a survey: its averages, and never who answered (ADR 0220).
/// </summary>
public sealed record SessionFeedbackDto
{
    /// <summary>When the survey stops accepting answers, or stopped.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>The average given to the trainer, or <see langword="null"/> while nobody has answered.</summary>
    public decimal? Trainer { get; init; }

    /// <summary>The average given to the training, or <see langword="null"/> while nobody has answered.</summary>
    public decimal? Training { get; init; }
}
