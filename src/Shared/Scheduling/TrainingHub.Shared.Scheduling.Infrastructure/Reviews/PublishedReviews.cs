using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Reviews;

/// <summary>
/// Which ratings and comments a training or a trainer has in public, and in which order, defined once for the
/// repository of the layered stack and the query handlers of the CQRS stack (ADR 0223).
/// </summary>
/// <remarks>
/// <para>
/// An answer names its session, and a session never changes its training nor its trainer. That is how a training
/// keeps its ratings when it moves to another trainer, and how its former trainer keeps theirs.
/// </para>
/// <para>
/// A comment is public while its answer holds one. The stars are added up apart from the comments, so an author who
/// takes a comment back and keeps their stars still counts in the average.
/// </para>
/// </remarks>
public static class PublishedReviews
{
    /// <summary>Reads the rating of a training.</summary>
    /// <param name="schedulingDbContext">The Scheduling context.</param>
    /// <param name="trainingId">The training.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The rating, or <see langword="null"/> while nobody has rated the training.</returns>
    public static Task<PublicRating?> GetTrainingRatingAsync(
        this SchedulingDbContext schedulingDbContext, TrainingId trainingId, CancellationToken cancellationToken)
        => ToRatingAsync(schedulingDbContext.AnswersAbout(trainingId).Select(answer => answer.TrainingReview.Stars), cancellationToken);

    /// <summary>Reads the rating of a trainer.</summary>
    /// <param name="schedulingDbContext">The Scheduling context.</param>
    /// <param name="trainerId">The trainer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The rating, or <see langword="null"/> while nobody has rated the trainer.</returns>
    public static Task<PublicRating?> GetTrainerRatingAsync(
        this SchedulingDbContext schedulingDbContext, TrainerId trainerId, CancellationToken cancellationToken)
        => ToRatingAsync(schedulingDbContext.AnswersAbout(trainerId).Select(answer => answer.TrainerReview.Stars), cancellationToken);

    /// <summary>Keeps the answers that comment on a training, the latest first.</summary>
    /// <remarks>A changed answer keeps the moment it was given, so its comment keeps its place.</remarks>
    /// <param name="schedulingDbContext">The Scheduling context.</param>
    /// <param name="trainingId">The training.</param>
    /// <returns>The answers, in a total order a page can be cut from.</returns>
    public static IOrderedQueryable<FeedbackAnswer> CommentsOn(
        this SchedulingDbContext schedulingDbContext, TrainingId trainingId)
        => schedulingDbContext.AnswersAbout(trainingId)
            .Where(answer => answer.TrainingReview.Comment != null)
            .NewestFirst<FeedbackAnswer, FeedbackAnswerId>();

    /// <summary>Keeps the answers that comment on a trainer, the latest first.</summary>
    /// <remarks>A changed answer keeps the moment it was given, so its comment keeps its place.</remarks>
    /// <param name="schedulingDbContext">The Scheduling context.</param>
    /// <param name="trainerId">The trainer.</param>
    /// <returns>The answers, in a total order a page can be cut from.</returns>
    public static IOrderedQueryable<FeedbackAnswer> CommentsOn(
        this SchedulingDbContext schedulingDbContext, TrainerId trainerId)
        => schedulingDbContext.AnswersAbout(trainerId)
            .Where(answer => answer.TrainerReview.Comment != null)
            .NewestFirst<FeedbackAnswer, FeedbackAnswerId>();

    private static IQueryable<FeedbackAnswer> AnswersAbout(this SchedulingDbContext schedulingDbContext, TrainingId trainingId)
        => schedulingDbContext.FeedbackAnswers
            .AsNoTracking()
            .Where(answer => schedulingDbContext.TrainingSessions.Any(session =>
                session.Id == answer.TrainingSessionId && session.TrainingId == trainingId));

    private static IQueryable<FeedbackAnswer> AnswersAbout(this SchedulingDbContext schedulingDbContext, TrainerId trainerId)
        => schedulingDbContext.FeedbackAnswers
            .AsNoTracking()
            .Where(answer => schedulingDbContext.TrainingSessions.Any(session =>
                session.Id == answer.TrainingSessionId && session.TrainerId == trainerId));

    // One row read, however many answers there are. Without an answer the grouping has no row at all.
    private static async Task<PublicRating?> ToRatingAsync(IQueryable<int> stars, CancellationToken cancellationToken)
    {
        var total = await stars
            .GroupBy(_ => 1)
            .Select(all => new { Ratings = all.Count(), Stars = all.Sum() })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return PublicRating.Create(total?.Ratings ?? 0, total?.Stars ?? 0).Match<PublicRating?>(rating => rating, _ => null);
    }
}
