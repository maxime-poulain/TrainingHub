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

    /// <summary>The author no longer has the right to write a comment.</summary>
    public static readonly ErrorCode CommentNotAllowed = new("FeedbackAnswer.CommentNotAllowed");

    /// <summary>The administration removed the answer of this enrollment, which cannot answer again.</summary>
    public static readonly ErrorCode Removed = new("FeedbackAnswer.Removed");

    /// <summary>A report names no ground of the closed set.</summary>
    public static readonly ErrorCode UnknownGround = new("FeedbackAnswer.UnknownGround");

    /// <summary>The administration already kept the comment as it stands.</summary>
    public static readonly ErrorCode CommentKept = new("FeedbackAnswer.CommentKept");

    /// <summary>A decision on a report is neither to keep nor to remove.</summary>
    public static readonly ErrorCode UnknownDecision = new("FeedbackAnswer.UnknownDecision");

    /// <summary>Another administrator decided about the report first.</summary>
    public static readonly ErrorCode ReportAlreadyDecided = new("FeedbackAnswer.ReportAlreadyDecided");
}
