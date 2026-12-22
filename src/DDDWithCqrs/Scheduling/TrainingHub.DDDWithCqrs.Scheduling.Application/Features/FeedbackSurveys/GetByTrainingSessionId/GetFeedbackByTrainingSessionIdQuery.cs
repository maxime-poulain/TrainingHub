using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetByTrainingSessionId;

/// <summary>
/// Reads what can be shown of the survey of a session, and only if the caller is its trainer.
/// </summary>
/// <param name="trainingSessionId">The session.</param>
public sealed class GetFeedbackByTrainingSessionIdQuery(Guid trainingSessionId) : IQuery<SessionFeedbackDto?>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; } = trainingSessionId;
}
