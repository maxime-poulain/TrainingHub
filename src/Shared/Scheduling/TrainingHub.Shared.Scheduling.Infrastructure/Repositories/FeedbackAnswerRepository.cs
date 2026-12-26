using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Reviews;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes answers to feedback surveys through EF Core.
/// </summary>
public sealed class FeedbackAnswerRepository(SchedulingDbContext schedulingDbContext) : IFeedbackAnswerRepository
{
    /// <inheritdoc />
    public async Task<FeedbackAnswer?> GetOwnAsync(
        EnrollmentId enrollmentId, UserId author, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackAnswers
            .FirstOrDefaultAsync(answer => answer.EnrollmentId == enrollmentId && answer.Author == author, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FeedbackAnswer>> GetByAuthorAsync(
        UserId author, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackAnswers
            .Where(answer => answer.Author == author)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FeedbackAnswer>> GetByEnrollmentsAsync(
        IReadOnlyCollection<EnrollmentId> enrollmentIds, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackAnswers
            .Where(answer => enrollmentIds.Contains(answer.EnrollmentId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FeedbackAnswer>> GetBySessionsAsync(
        IReadOnlyCollection<TrainingSessionId> trainingSessionIds, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackAnswers
            .AsNoTracking()
            .Where(answer => trainingSessionIds.Contains(answer.TrainingSessionId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public Task<PublicRating?> GetTrainingRatingAsync(TrainingId trainingId, CancellationToken cancellationToken = default)
        => PublishedReviews.GetTrainingRatingAsync(schedulingDbContext, trainingId, cancellationToken);

    /// <inheritdoc />
    public Task<PublicRating?> GetTrainerRatingAsync(TrainerId trainerId, CancellationToken cancellationToken = default)
        => PublishedReviews.GetTrainerRatingAsync(schedulingDbContext, trainerId, cancellationToken);

    /// <inheritdoc />
    public async Task<PagedResult<FeedbackAnswer>> GetTrainingCommentsPageAsync(
        TrainingId trainingId, PageRequest paging, CancellationToken cancellationToken = default)
        => await schedulingDbContext.CommentsOn(trainingId)
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<PagedResult<FeedbackAnswer>> GetTrainerCommentsPageAsync(
        TrainerId trainerId, PageRequest paging, CancellationToken cancellationToken = default)
        => await schedulingDbContext.CommentsOn(trainerId)
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<FeedbackAnswer?> GetByCommentAsync(
        FeedbackCommentId commentId, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackAnswers
            .FirstOrDefaultAsync(
                answer => answer.TrainerCommentId == commentId || answer.TrainingCommentId == commentId, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<FeedbackAnswer?> GetByReportAsync(CommentReportId reportId, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackAnswers
            .FirstOrDefaultAsync(answer => answer.Reports.Any(report => report.Id == reportId), cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(FeedbackAnswer feedbackAnswer) => schedulingDbContext.FeedbackAnswers.Add(feedbackAnswer);

    /// <inheritdoc />
    public void Update(FeedbackAnswer feedbackAnswer) => schedulingDbContext.MarkRootAsChanged(feedbackAnswer);

    /// <inheritdoc />
    public void Delete(FeedbackAnswer feedbackAnswer) => schedulingDbContext.FeedbackAnswers.Remove(feedbackAnswer);
}
