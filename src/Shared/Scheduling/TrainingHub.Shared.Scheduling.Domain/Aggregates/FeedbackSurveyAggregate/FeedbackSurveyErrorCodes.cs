using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;

/// <summary>
/// Everything that can go wrong with a feedback survey, named by the aggregate that owns the rule
/// (ADR 0015).
/// </summary>
public static class FeedbackSurveyErrorCodes
{
    /// <summary>A rating falls outside the scale from 1 to 5.</summary>
    public static readonly ErrorCode InvalidRating = new("FeedbackSurvey.InvalidRating");

    /// <summary>The survey has reached its deadline.</summary>
    public static readonly ErrorCode Closed = new("FeedbackSurvey.Closed");

    /// <summary>The enrollment attended no class that was given.</summary>
    public static readonly ErrorCode NotInvited = new("FeedbackSurvey.NotInvited");

    /// <summary>The enrollment has already answered.</summary>
    public static readonly ErrorCode AlreadyAnswered = new("FeedbackSurvey.AlreadyAnswered");

    /// <summary>The totals cannot come from that number of answers.</summary>
    public static readonly ErrorCode InvalidTally = new("FeedbackSurvey.InvalidTally");

    /// <summary>The session is not completed, so nobody is asked about it yet.</summary>
    public static readonly ErrorCode SessionNotCompleted = new("FeedbackSurvey.SessionNotCompleted");

    /// <summary>Answers are still accepted, so no average is read.</summary>
    public static readonly ErrorCode StillOpen = new("FeedbackSurvey.StillOpen");

    /// <summary>The survey closed with too few answers to show anything about them.</summary>
    public static readonly ErrorCode TooFewAnswers = new("FeedbackSurvey.TooFewAnswers");
}
