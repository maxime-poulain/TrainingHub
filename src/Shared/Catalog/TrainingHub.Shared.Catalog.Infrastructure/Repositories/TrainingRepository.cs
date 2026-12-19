using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.Specifications;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace TrainingHub.Shared.Catalog.Infrastructure.Repositories;

/// <summary>
/// Entity Framework Core implementation of <see cref="ITrainingRepository"/>,
/// <see cref="IUniquenessTitleChecker"/> and <see cref="ITrainingCounter"/>.
/// Provides data access for the Training aggregate using the Specification pattern.
/// </summary>
public sealed class TrainingRepository(TrainingContext trainingContext)
    : ITrainingRepository, IUniquenessTitleChecker, ITrainingCounter
{
    /// <inheritdoc />
    public async Task<ICatalogQuotaLock> LockQuotaAsync(TrainerId trainerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainerId);
        var transaction = await trainingContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            // SQLite starts a write transaction. SQL Server needs a shared point of contention
            // even for two different titles in an empty catalog. Read the count in a separate
            // statement after the wait so its snapshot includes the preceding commit (ADR 0163).
            if (trainingContext.Database.IsSqlServer())
            {
                await trainingContext.Database.ExecuteSqlAsync(
                    $"SELECT [Id] FROM [Trainer] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {trainerId.Value}",
                    cancellationToken);
            }

            return new CatalogQuotaLock(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class CatalogQuotaLock(IDbContextTransaction transaction) : ICatalogQuotaLock
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }

    /// <summary>
    /// Finds a training by identifier, or <see langword="null"/> when there is none.
    /// </summary>
    public async Task<Training?> GetByIdAsync(TrainingId id, CancellationToken cancellationToken = default) =>
        await trainingContext
            .Trainings
            .FirstOrDefaultAsync(training => training.Id == id, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Checks whether a training with the given title already exists for the specified trainer,
    /// using the <see cref="TrainingTitleExistsForTrainerSpecification"/>.
    /// </summary>
    public async Task<bool> TitleForTrainerExistsAsync(
        TrainingTitle title,
        TrainerId trainerId,
        CancellationToken cancellationToken = default)
    {
        // The specification travels as its Criteria: the repository is where a rule's expression
        // meets the database, and no evaluator is needed to hand a predicate to a Where.
        var spec = new TrainingTitleExistsForTrainerSpecification(title, trainerId);

        return await trainingContext.Trainings
            .AnyAsync(spec.Criteria, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Counts the trainings that hold a place in the given trainer's quota — the data half of the
    /// catalog-capacity rule, whose decision stays in <see cref="Training.CreateAsync"/>.
    /// </summary>
    /// <remarks>
    /// Two clauses that are not the same kind of thing, and are written apart for it: the
    /// <c>Where</c> scopes the rows to one trainer, which states no rule, while the count carries
    /// <see cref="TrainingCountsTowardTheQuotaSpecification"/>, which states one — only a training
    /// its owner withdrew frees a slot (ADR 0028, ADR 0050, ADR 0052).
    /// </remarks>
    public async Task<int> CountForTrainerAsync(
        TrainerId trainerId,
        CancellationToken cancellationToken = default)
    {
        var counted = new TrainingCountsTowardTheQuotaSpecification();

        return await trainingContext.Trainings
            .Where(training => training.TrainerId == trainerId)
            .CountAsync(counted.Criteria, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Registers a new training to be written when the unit of work commits.
    /// </summary>
    public void Add(Training training)
    {
        trainingContext.Trainings.Add(training);
    }

    // Marking the aggregate modified is what makes optimistic concurrency work here,
    // not just a formality on an already-tracked instance: it guarantees an UPDATE on
    // the Training row, and therefore a check of its concurrency token, whatever the
    // edition changed. Every part of a training now lives on that row — the topics
    // included, since ADR 0107 — but the guarantee should not depend on that staying so.

    /// <summary>
    /// Marks a training as changed.
    /// </summary>
    public void Update(Training training)
    {
        trainingContext.Trainings.Update(training);
    }

    /// <summary>
    /// Registers a training for removal.
    /// </summary>
    public void Delete(Training training)
    {
        trainingContext.Trainings.Remove(training);
    }

    /// <summary>
    /// Registers several trainings for removal in one go.
    /// </summary>
    public void Delete(IEnumerable<Training> trainings)
    {
        trainingContext.Trainings.RemoveRange(trainings);
    }

    /// <summary>
    /// Retrieves all trainings belonging to the specified trainer.
    /// </summary>
    /// <remarks>
    /// A plain <c>Where</c>, and it used to be a specification. "The trainings of X" states no
    /// rule — it is data scoping, and dressing it as a domain concept was the first step of the
    /// drift ADR 0028 closes: a specification names a business rule, or it does not exist.
    /// </remarks>
    public async Task<ICollection<Training>> GetByTrainerIdAsync(TrainerId trainerId, CancellationToken cancellationToken = default)
    {
        return await trainingContext.Trainings
            .Where(training => training.TrainerId == trainerId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one page of a trainer's trainings, newest first.
    /// </summary>
    /// <remarks>
    /// The same order every paged read uses — <c>NewestFirst</c> is the only way to obtain the
    /// <see cref="IOrderedQueryable{T}"/> the paging extension demands, so this read cannot page
    /// inconsistently with the CQRS host's. What differs is the bill: this one materializes the
    /// aggregates whole, topics included, because handing back aggregates is what a repository is
    /// for; the query handlers project the same page into columns. See ADR 0029.
    /// </remarks>
    public async Task<PagedResult<Training>> GetPageByTrainerIdAsync(
        TrainerId trainerId,
        PageRequest paging,
        CancellationToken cancellationToken = default)
    {
        return await trainingContext.Trainings
            .Where(training => training.TrainerId == trainerId)
            .NewestFirst<Training, TrainingId>()
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Reads one page of trainings across every trainer, newest first, narrowed by what is given.
    /// </summary>
    /// <remarks>
    /// Every filter is composed onto the queryable <em>before</em> the page is taken, so the count
    /// and the page describe the same set. Filtering afterwards would answer a short page with a
    /// total about a different question, which is the defect a paged list hides best.
    /// <para>
    /// The term reaches the title and nothing else, and it only reaches it at all since ADR 0060:
    /// <c>training.Title.Value.Contains(term)</c> answered "could not be translated" for as long as
    /// the title was a converted column, and translates now that it is a complex property. That was
    /// checked rather than assumed, in both directions.
    /// </para>
    /// <para>
    /// A blank term is no term, stated here as well as at the boundary so the method is total on its
    /// own — the same reading its sibling on the trainers' side gives.
    /// </para>
    /// </remarks>
    public async Task<PagedResult<Training>> GetPageAsync(
        TrainingStatus? status,
        string? search,
        PageRequest paging,
        CancellationToken cancellationToken = default)
    {
        var trainings = trainingContext.Trainings.AsQueryable();

        if (status is not null)
        {
            trainings = trainings.Where(training => training.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            trainings = trainings.Where(training => training.Title.Value.Contains(term));
        }

        return await trainings
            .NewestFirst<Training, TrainingId>()
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);
    }
}
