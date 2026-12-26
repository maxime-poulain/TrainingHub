using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;

/// <summary>
/// Everything that can go wrong with an answer to a feedback survey, named by the aggregate that owns the
/// rule (ADR 0015). Whether answers are accepted at all is the survey's to say.
/// </summary>
public static class FeedbackAnswerErrorCodes
{
    /// <summary>A rating falls outside the scale from 1 to 5 stars.</summary>
    public static readonly ErrorCode InvalidRating = new("FeedbackAnswer.InvalidRating");

    /// <summary>A comment is longer than allowed.</summary>
    public static readonly ErrorCode CommentTooLong = new("FeedbackAnswer.CommentTooLong");

    /// <summary>A trainer or a training has no rating to show, because nobody has given one.</summary>
    public static readonly ErrorCode NotRated = new("FeedbackAnswer.NotRated");
}
