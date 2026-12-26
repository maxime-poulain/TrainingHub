using System.Linq.Expressions;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// How a survey and its answers reach their readers, written once for both stacks. Whether there is an average
/// is decided by <see cref="FeedbackAverages"/> and nowhere else.
/// </summary>
public static class FeedbackProjections
{
    /// <summary>What the trainer and the administration read of a survey.</summary>
    /// <param name="closesAt">When the survey stops accepting answers.</param>
    /// <param name="answers">How many answers were given. It decides whether there are averages, and is not shown.</param>
    /// <param name="trainerStars">The stars they gave the trainer, added up.</param>
    /// <param name="trainingStars">The stars they gave the training, added up.</param>
    /// <returns>The read model, without averages while nobody has answered.</returns>
    public static SessionFeedbackDto ToFeedbackDto(
        DateTimeOffset closesAt, int answers, int trainerStars, int trainingStars)
        => FeedbackAverages.Create(answers, trainerStars, trainingStars).Match(
            averages => new SessionFeedbackDto { ClosesAt = closesAt, Trainer = averages.Trainer, Training = averages.Training },
            _ => new SessionFeedbackDto { ClosesAt = closesAt });

    /// <summary>What a participant reads back of their own answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="survey">The survey it was given to.</param>
    /// <param name="now">The instant of the read.</param>
    /// <returns>The read model, which names nobody.</returns>
    public static FeedbackAnswerDto ToAnswerDto(FeedbackAnswer answer, FeedbackSurvey survey, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(survey);

        return new FeedbackAnswerDto(
            ToReviewDto(answer.TrainerReview),
            ToReviewDto(answer.TrainingReview),
            survey.ClosesAt,
            survey.AcceptsAnswersAt(now).Match(() => true, _ => false));
    }

    /// <summary>What anybody reads about a trainer or a training.</summary>
    /// <param name="rating">The rating, or <see langword="null"/> while nobody has given one.</param>
    /// <param name="comments">One page of the comments.</param>
    /// <returns>The read model.</returns>
    public static PublicReviewsDto ToPublicReviewsDto(PublicRating? rating, PagedResult<PublicCommentDto> comments)
        => new(rating is null ? null : new PublicRatingDto(rating.Average, rating.Range.Name), comments);

    /// <summary>What anybody reads of an answer that comments on the training.</summary>
    /// <returns>A projection that selects the comment and its own identifier.</returns>
    public static Expression<Func<FeedbackAnswer, PublicCommentDto>> ToTrainingCommentExpression()
        => answer => new PublicCommentDto(answer.TrainingCommentId.Value, answer.TrainingReview.Comment!);

    /// <summary>What anybody reads of an answer that comments on the trainer.</summary>
    /// <returns>A projection that selects the comment and its own identifier.</returns>
    public static Expression<Func<FeedbackAnswer, PublicCommentDto>> ToTrainerCommentExpression()
        => answer => new PublicCommentDto(answer.TrainerCommentId.Value, answer.TrainerReview.Comment!);

    /// <summary>Joins each surveyed session to what the Catalog calls its training.</summary>
    /// <param name="page">The sessions, as read.</param>
    /// <param name="titles">Where a training's title is asked.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same page, with its titles.</returns>
    public static async Task<PagedResult<SurveyedSessionDto>> WithTitlesAsync(
        this PagedResult<SurveyedSessionDto> page, ITrainingTitleQuery titles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(titles);

        var found = await titles.FindTitlesAsync([.. page.Items.Select(item => item.TrainingId).Distinct()], cancellationToken);
        return page.Map(item => item with { TrainingTitle = found.GetValueOrDefault(item.TrainingId) });
    }

    /// <summary>Joins each enrollment of a page to the survey that invites it or has its answer, if one does.</summary>
    /// <param name="page">The enrollments with their sessions.</param>
    /// <param name="invitations">Where the invitations are asked.</param>
    /// <param name="now">The instant of the read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same page.</returns>
    public static async Task<PagedResult<EnrollmentDto>> WithFeedbackAsync(
        this PagedResult<EnrollmentDto> page,
        IFeedbackInvitationQuery invitations,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(invitations);

        var found = await invitations.GetByEnrollmentIdsAsync(
            [.. page.Items.Where(MayBeInvited).Select(item => item.Id)], now, cancellationToken);
        return page.Map(item => item with { Feedback = found.GetValueOrDefault(item.Id) });
    }

    /// <summary>Joins one enrollment to the survey that invites it or has its answer, if one does.</summary>
    /// <param name="enrollment">The enrollment with its session.</param>
    /// <param name="invitations">Where the invitation is asked.</param>
    /// <param name="now">The instant of the read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same enrollment.</returns>
    public static async Task<EnrollmentDto> WithFeedbackAsync(
        this EnrollmentDto enrollment,
        IFeedbackInvitationQuery invitations,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(invitations);

        return MayBeInvited(enrollment)
            ? enrollment with
            {
                Feedback = (await invitations.GetByEnrollmentIdsAsync([enrollment.Id], now, cancellationToken))
                    .GetValueOrDefault(enrollment.Id)
            }
            : enrollment;
    }

    private static SubjectReviewDto ToReviewDto(SubjectReview review) => new(review.Stars, review.Comment);

    // Only a completed session has a survey, so most pages ask nothing.
    private static bool MayBeInvited(EnrollmentDto enrollment)
        => enrollment.Status == EnrollmentStatus.Confirmed.Name
           && enrollment.Session?.Status == TrainingSessionStatus.Completed.Name;
}
