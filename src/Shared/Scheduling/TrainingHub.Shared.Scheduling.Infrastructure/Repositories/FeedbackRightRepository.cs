using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes the right of the warned members to answer surveys through EF Core.
/// </summary>
public sealed class FeedbackRightRepository(SchedulingDbContext schedulingDbContext) : IFeedbackRightRepository
{
    /// <inheritdoc />
    public async Task<FeedbackRight?> GetByMemberAsync(UserId member, CancellationToken cancellationToken = default)
        => await schedulingDbContext.FeedbackRights
            .FirstOrDefaultAsync(right => right.Id == member, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<FeedbackRight?> GetByAuthorOfAsync(
        RemovedAnswer removedAnswer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(removedAnswer);

        return removedAnswer.Author is { } author
            ? await GetByMemberAsync(author, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <inheritdoc />
    public void Add(FeedbackRight feedbackRight) => schedulingDbContext.FeedbackRights.Add(feedbackRight);

    /// <inheritdoc />
    public void Update(FeedbackRight feedbackRight) => schedulingDbContext.MarkRootAsChanged(feedbackRight);

    /// <inheritdoc />
    public void Delete(FeedbackRight feedbackRight) => schedulingDbContext.FeedbackRights.Remove(feedbackRight);
}
