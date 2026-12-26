using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes the answers the administration removed through EF Core.
/// </summary>
public sealed class RemovedAnswerRepository(SchedulingDbContext schedulingDbContext) : IRemovedAnswerRepository
{
    /// <inheritdoc />
    public async Task<RemovedAnswer?> GetByIdAsync(RemovedAnswerId id, CancellationToken cancellationToken = default)
        => await schedulingDbContext.RemovedAnswers
            .FirstOrDefaultAsync(removed => removed.Id == id, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<RemovedAnswer>> GetByMemberAsync(UserId member, CancellationToken cancellationToken = default)
        => await schedulingDbContext.RemovedAnswers
            .Where(removed => removed.Author == member)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public Task<IReadOnlyList<RemovedAnswer>> GetByAuthorOfAsync(
        FeedbackAnswer answer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);

        // An answer retention unlinked names its own key as its author, which no removed answer does.
        return GetByMemberAsync(answer.Author, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<RemovedAnswer>> GetByEnrollmentsAsync(
        IReadOnlyCollection<EnrollmentId> enrollmentIds, CancellationToken cancellationToken = default)
        => await schedulingDbContext.RemovedAnswers
            .Where(removed => removed.EnrollmentId != null && enrollmentIds.Contains(removed.EnrollmentId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(RemovedAnswer removedAnswer) => schedulingDbContext.RemovedAnswers.Add(removedAnswer);

    /// <inheritdoc />
    public void Update(RemovedAnswer removedAnswer) => schedulingDbContext.MarkRootAsChanged(removedAnswer);

    /// <inheritdoc />
    public void Delete(RemovedAnswer removedAnswer) => schedulingDbContext.RemovedAnswers.Remove(removedAnswer);
}
