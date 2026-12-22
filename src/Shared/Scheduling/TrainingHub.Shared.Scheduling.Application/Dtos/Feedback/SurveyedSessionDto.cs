namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>A completed session with its survey, as the administration lists them.</summary>
public sealed record SurveyedSessionDto
{
    /// <summary>The session.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The training it delivered.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>What the Catalog calls the training, or <see langword="null"/> when it no longer holds it.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>When its first class started.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When its last class ended.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>What can be read of its survey.</summary>
    public required SessionFeedbackDto Feedback { get; init; }
}
