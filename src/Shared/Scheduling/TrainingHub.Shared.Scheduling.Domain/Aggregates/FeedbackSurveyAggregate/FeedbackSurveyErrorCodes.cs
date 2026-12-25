using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;

/// <summary>
/// Everything that can go wrong with a feedback survey, named by the aggregate that owns the rule
/// (ADR 0015).
/// </summary>
public static class FeedbackSurveyErrorCodes
{
    /// <summary>The survey has reached its deadline.</summary>
    public static readonly ErrorCode Closed = new("FeedbackSurvey.Closed");

    /// <summary>The enrollment attended no class that was given.</summary>
    public static readonly ErrorCode NotInvited = new("FeedbackSurvey.NotInvited");

    /// <summary>The session is not completed, so nobody is asked about it yet.</summary>
    public static readonly ErrorCode SessionNotCompleted = new("FeedbackSurvey.SessionNotCompleted");

    /// <summary>Nobody has answered, so there is no average.</summary>
    public static readonly ErrorCode NoAnswers = new("FeedbackSurvey.NoAnswers");
}
