using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reminders;

/// <summary>
/// One line of the survey reminder ledger: a survey whose participants were reminded (ADR 0221).
/// </summary>
/// <remarks>
/// Keyed by the survey, so the database refuses a second line whichever host writes it. It says neither who was
/// reminded nor who had answered.
/// </remarks>
public sealed class FeedbackReminder
{
    /// <summary>Initializes a line of the ledger.</summary>
    /// <param name="feedbackSurveyId">The survey.</param>
    /// <param name="recordedOn">When the line was written.</param>
    public FeedbackReminder(FeedbackSurveyId feedbackSurveyId, DateTimeOffset recordedOn)
    {
        FeedbackSurveyId = feedbackSurveyId;
        RecordedOn = recordedOn;
    }

    /// <summary>The survey.</summary>
    public FeedbackSurveyId FeedbackSurveyId { get; private set; }

    /// <summary>When the line was written.</summary>
    public DateTimeOffset RecordedOn { get; private set; }
}
