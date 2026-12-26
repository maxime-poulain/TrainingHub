using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Expose what a survey lets its readers know.</summary>
public static class FeedbackMappings
{
    /// <summary>Map the invitation of one enrollment to its participant.</summary>
    public static FeedbackInvitationHttpResponse ToHttp(this FeedbackInvitationDto invitation)
    {
        ArgumentNullException.ThrowIfNull(invitation);
        return new FeedbackInvitationHttpResponse
        {
            ClosesAt = invitation.ClosesAt,
            Answered = invitation.Answered,
            CanComment = invitation.CanComment,
            SuspendedUntil = invitation.SuspendedUntil,
            Removed = invitation.Removed
        };
    }

    /// <summary>Map the caller's own right to answer surveys.</summary>
    public static FeedbackRightHttpResponse ToHttp(this FeedbackRightDto right)
    {
        ArgumentNullException.ThrowIfNull(right);
        return new FeedbackRightHttpResponse
        {
            CanAnswer = right.CanAnswer,
            SuspendedUntil = right.SuspendedUntil,
            ActiveWarnings =
            [
                .. right.ActiveWarnings.Select(warning => new ActiveWarningHttpResponse
                {
                    DecidedAt = warning.DecidedAt,
                    EndsAt = warning.EndsAt,
                    Ground = warning.Ground
                })
            ]
        };
    }

    /// <summary>Map the results of a survey.</summary>
    public static SessionFeedbackHttpResponse ToHttp(this SessionFeedbackDto feedback)
    {
        ArgumentNullException.ThrowIfNull(feedback);
        return new SessionFeedbackHttpResponse
        {
            ClosesAt = feedback.ClosesAt,
            Trainer = feedback.Trainer,
            Training = feedback.Training
        };
    }

    /// <summary>Map a participant's own answer.</summary>
    public static FeedbackAnswerHttpResponse ToHttp(this FeedbackAnswerDto answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return new FeedbackAnswerHttpResponse
        {
            Trainer = answer.Trainer.ToHttp(),
            Training = answer.Training.ToHttp(),
            ClosesAt = answer.ClosesAt,
            CanChange = answer.CanChange
        };
    }

    private static SubjectReviewHttpResponse ToHttp(this SubjectReviewDto review)
        => new() { Stars = review.Stars, Comment = review.Comment };

    /// <summary>Map what anybody reads about a trainer or a training.</summary>
    public static PublicReviewsHttpResponse ToHttp(this PublicReviewsDto reviews)
    {
        ArgumentNullException.ThrowIfNull(reviews);
        return new PublicReviewsHttpResponse
        {
            Rating = reviews.Rating is null
                ? null
                : new PublicRatingHttpResponse { Average = reviews.Rating.Average, Range = reviews.Rating.Range },
            Comments = reviews.Comments.ToHttp(ToHttp)
        };
    }

    private static List<PublicCommentHttpResponse> ToHttp(IEnumerable<PublicCommentDto> comments)
        => [.. comments.Select(comment => new PublicCommentHttpResponse { CommentId = comment.CommentId, Text = comment.Text })];

    /// <summary>Map one page of surveyed sessions.</summary>
    public static List<SurveyedSessionHttpResponse> ToHttp(this IEnumerable<SurveyedSessionDto> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return
        [
            .. sessions.Select(session => new SurveyedSessionHttpResponse
            {
                TrainingSessionId = session.TrainingSessionId,
                TrainingTitle = session.TrainingTitle,
                StartsAt = session.StartsAt,
                EndsAt = session.EndsAt,
                Feedback = session.Feedback.ToHttp()
            })
        ];
    }
}
