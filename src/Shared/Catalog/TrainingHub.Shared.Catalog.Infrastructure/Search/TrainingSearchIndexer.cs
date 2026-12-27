using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Catalog.Application.Search;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Search;

namespace TrainingHub.Shared.Catalog.Infrastructure.Search;

/// <summary>
/// The search index, kept in two tables of the same database (ADR 0059).
/// </summary>
/// <remarks>
/// The adapter that replaced the fake. It is the only writer of either table, which is what lets
/// this class alone decide what a document is: an entry a visitor reads, and the tokens it is found
/// by. Every caller is an outbox consumer reading a committed fact that a lapsed lease may deliver
/// again, or a retry may deliver after a later one (ADR 0025, ADR 0034).
/// <para>
/// So a fact says what to look at and never what to write. Each operation reads the present state of
/// the training or of its trainer and follows it, which makes the order and the number of the
/// deliveries indifferent: whichever fact comes last, the entry it leaves is the one the write model
/// describes. Operations run one at a time, for the reason <see cref="InTurnAsync"/> gives.
/// </para>
/// <para>
/// The port carries two identifiers and no document, so the document is read back here. That is one
/// read for the one training a fact just spoke about — not the per-training rebuild ADR 0056
/// rejected for a sanction, which is why the sanction's two operations below read the trainer's
/// standing and still touch no training row at all.
/// </para>
/// </remarks>
public sealed class TrainingSearchIndexer(TrainingContext trainingContext) : ITrainingSearchIndexer
{
    /// <inheritdoc />
    /// <remarks>
    /// A training the write model no longer holds is indexed as nothing: the deletion's own fact
    /// carries the removal, and inventing an entry here would race it into existence again.
    /// </remarks>
    public async Task IndexAsync(
        Guid trainingId,
        Guid trainerId,
        CancellationToken cancellationToken = default)
    {
        // The typed identifiers refuse an empty Guid, and this runs nowhere near the validation
        // pipeline that turns a malformed request into a 400 — the trap TrainingOwnerQuery met.
        if (trainingId == Guid.Empty || trainerId == Guid.Empty)
        {
            return;
        }

        await InTurnAsync(() => DescribeAsync(trainingId, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The tokens go with the entry through the cascading foreign key, in the database engine, with
    /// no tracker involved — the same shape the outbox's ledger rides (ADR 0034).
    /// </remarks>
    public async Task RemoveAsync(Guid trainingId, CancellationToken cancellationToken = default)
    {
        if (trainingId == Guid.Empty)
        {
            return;
        }

        var id = TrainingId.Create(trainingId);

        await InTurnAsync(
            () => trainingContext.Set<TrainingSearchEntry>()
                .Where(entry => entry.TrainingId == trainingId
                                && !trainingContext.Trainings.Any(training =>
                                    training.Id == id && training.Status == TrainingStatus.Published))
                .ExecuteDeleteAsync(cancellationToken),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task HideTrainerCatalogAsync(
        Guid trainerId,
        CancellationToken cancellationToken = default) =>
        await FollowStandingAsync(trainerId, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task ShowTrainerCatalogAsync(
        Guid trainerId,
        CancellationToken cancellationToken = default) =>
        await FollowStandingAsync(trainerId, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Gives a whole catalog the visibility its trainer's standing calls for, in one statement.
    /// </summary>
    /// <remarks>
    /// What ADR 0056 promised a real adapter would do: one call about a trainer, one statement over
    /// their entries, and each training's own publication untouched — so a lifting puts back exactly
    /// what was published and never what was merely written. A suspension and a reinstatement ask
    /// the same question, because either can be delivered after the other.
    /// </remarks>
    private async Task FollowStandingAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        if (trainerId == Guid.Empty)
        {
            return;
        }

        await InTurnAsync(
            async () =>
            {
                var hidden = await IsHiddenAsync(TrainerId.Create(trainerId), cancellationToken)
                    .ConfigureAwait(false);

                await trainingContext.Set<TrainingSearchEntry>()
                    .Where(entry => entry.TrainerId == trainerId)
                    .ExecuteUpdateAsync(
                        entry => entry.SetProperty(candidate => candidate.IsTrainerHidden, hidden),
                        cancellationToken)
                    .ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one operation on the index once every other one has finished, and commits it.
    /// </summary>
    /// <remarks>
    /// Each host runs a delivery worker, so two facts can reach the index together. Without a turn,
    /// one could read the write model, let a competing change commit and be delivered, then write
    /// what it had read before. A change commits before its fact is delivered, so the operation that
    /// takes its turn last reads that change, and what it writes stays.
    /// <para>
    /// The lock covers the whole index because a sanction writes to every entry of a trainer and a
    /// new training has no entry to lock yet. Only delivery workers take it. A visitor reads the
    /// committed version of the rows and waits for nothing (ADR 0094), and no request writes here.
    /// </para>
    /// </remarks>
    private async Task InTurnAsync(Func<Task> operation, CancellationToken cancellationToken)
    {
        await using var transaction = await trainingContext.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        // SQLite admits one writer already. On SQL Server the lock comes in a statement of its own,
        // before the write model is read: under READ_COMMITTED_SNAPSHOT a statement reads what was
        // committed when it began, so one that waited would answer from before the wait. The same
        // two steps as the lock on a trainer's quota (ADR 0094, ADR 0163).
        if (trainingContext.Database.IsSqlServer())
        {
            await trainingContext.Database.ExecuteSqlAsync(
                $"SELECT TOP (1) [TrainingId] FROM [TrainingSearchEntry] WITH (TABLOCKX, HOLDLOCK)",
                cancellationToken).ConfigureAwait(false);
        }

        await operation().ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the entry of a training as the write model describes it now, if it still holds it.
    /// </summary>
    private async Task DescribeAsync(Guid trainingId, CancellationToken cancellationToken)
    {
        var document = await ReadDocumentAsync(trainingId, cancellationToken).ConfigureAwait(false);

        if (document is null)
        {
            return;
        }

        try
        {
            var entry = await trainingContext.Set<TrainingSearchEntry>()
                .Include(candidate => candidate.Terms)
                .Include(candidate => candidate.Topics)
                // Two sibling collections in one query would join into Terms × Topics rows per
                // entry; split queries read each collection once, and nothing writes between them
                // because this operation holds its turn.
                .AsSplitQuery()
                .FirstOrDefaultAsync(candidate => candidate.TrainingId == trainingId, cancellationToken)
                .ConfigureAwait(false);

            if (entry is null)
            {
                entry = new TrainingSearchEntry(trainingId);
                trainingContext.Set<TrainingSearchEntry>().Add(entry);
            }

            entry.Describe(
                document.TrainerId,
                document.Title,
                document.FirstPublishedOnUtc,
                document.IsPublished,
                document.IsTrainerHidden,
                SearchTerms.Of(document.Title),
                document.Topics);

            await trainingContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ForgetTheIndex();
        }
    }

    /// <summary>
    /// Stops tracking the rows of the index, and only them.
    /// </summary>
    /// <remarks>
    /// This session outlives the operation, and the index does not own it. An entry left in the
    /// tracker would clash with the one written after a removal the tracker never saw, and clearing
    /// the tracker would drop what the other consumers of the same fact put there.
    /// </remarks>
    private void ForgetTheIndex()
    {
        foreach (var row in trainingContext.ChangeTracker.Entries()
                     .Where(row => row.Entity is TrainingSearchEntry or TrainingSearchTerm or TrainingSearchTopic)
                     .ToList())
        {
            row.State = EntityState.Detached;
        }
    }

    /// <summary>
    /// Reads back what the index needs to hold, or nothing when the training is gone.
    /// </summary>
    /// <remarks>
    /// The owner is the training's own rather than the one the fact names, because an edit can be
    /// delivered after the transfer that followed it. Their standing is read rather than taken from
    /// the entry that may already exist, because a transfer can move a training into a hidden
    /// catalog — and back out of one.
    /// </remarks>
    private async Task<SearchDocument?> ReadDocumentAsync(Guid trainingId, CancellationToken cancellationToken)
    {
        var id = TrainingId.Create(trainingId);

        // A few columns rather than the aggregate: the write model is not this adapter's to load,
        // and an index that held a Training would be tempted to ask it questions.
        var training = await trainingContext.Trainings
            .AsNoTracking()
            .Where(candidate => candidate.Id == id)
            .Select(candidate => new
            {
                candidate.TrainerId,
                Title = candidate.Title.Value,
                candidate.FirstPublishedOn,
                IsPublished = candidate.Status == TrainingStatus.Published,
                // The whole column, and the names taken from it once read: the topics are one JSON
                // value on the row, and reading it whole is a plain column on every provider
                // where unpacking it in SQL needs an APPLY that SQLite does not have (ADR 0107).
                Topics = EF.Property<List<Topic>>(candidate, TrainingConfiguration.TopicsField)
            })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (training is null)
        {
            return null;
        }

        return new SearchDocument(
            training.TrainerId.Value,
            training.Title,
            training.FirstPublishedOn?.UtcDateTime,
            training.IsPublished,
            await IsHiddenAsync(training.TrainerId, cancellationToken).ConfigureAwait(false),
            [.. training.Topics.Select(topic => topic.Name)]);
    }

    /// <summary>
    /// Whether a trainer's catalog is out of public view: it is, unless they are in good standing.
    /// </summary>
    /// <remarks>
    /// Asked that way round so that an erased trainer, who has no standing at all, offers nothing.
    /// </remarks>
    private async Task<bool> IsHiddenAsync(TrainerId trainerId, CancellationToken cancellationToken) =>
        !await trainingContext.Trainers
            .AsNoTracking()
            .AnyAsync(
                trainer => trainer.Id == trainerId && trainer.Status == TrainerStatus.Active,
                cancellationToken)
            .ConfigureAwait(false);

    /// <summary>What the write model makes the index know about one training.</summary>
    private sealed record SearchDocument(
        Guid TrainerId,
        string Title,
        DateTime? FirstPublishedOnUtc,
        bool IsPublished,
        bool IsTrainerHidden,
        IReadOnlyList<string> Topics);
}
