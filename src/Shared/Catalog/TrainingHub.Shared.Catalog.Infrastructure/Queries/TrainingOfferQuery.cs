using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.Specifications;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Catalog.Infrastructure.Queries;

/// <summary>
/// The Catalog's answer to <see cref="ITrainingOfferQuery"/>: one join, answered by the database.
/// </summary>
/// <remarks>
/// The write model rather than the search index. The index holds the same public visibility —
/// published, and offered by a trainer who is not suspended (ADR 0050, ADR 0056) — but learns of
/// it after the commit, through the outbox; a session published on it could follow a training the
/// trainer withdrew a moment earlier (ADR 0119). An unknown identifier is simply not on offer.
/// </remarks>
/// <param name="trainingContext">The Catalog's own context, the only place this fact is stored.</param>
public sealed class TrainingOfferQuery(TrainingContext trainingContext) : ITrainingOfferQuery
{
    /// <inheritdoc />
    public async Task<bool> IsOnOfferAsync(Guid trainingId, CancellationToken cancellationToken = default)
    {
        if (trainingId == Guid.Empty)
        {
            return false;
        }

        var id = TrainingId.Create(trainingId);

        return await OnOffer()
            .AnyAsync(offered => offered == id, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<IReadOnlySet<Guid>> FindOnOfferAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default) =>
        AmongAsync(trainingIds, OnOffer, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlySet<Guid>> FindWithheldAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default) =>
        AmongAsync(trainingIds, Withheld, cancellationToken);

    // Which of the trainings named are among those a definition selects. A page that names no
    // training is answered without a read.
    private static async Task<IReadOnlySet<Guid>> AmongAsync(
        IReadOnlyCollection<Guid> trainingIds,
        Func<IQueryable<TrainingId>> selected,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trainingIds);

        var ids = trainingIds.Where(id => id != Guid.Empty).Distinct().Select(TrainingId.Create).ToList();

        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var found = await selected()
            .Where(training => ids.Contains(training))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return found.Select(training => training.Value).ToHashSet();
    }

    // The one definition both answers read: published, and offered by a trainer who is not suspended.
    private IQueryable<TrainingId> OnOffer() =>
        trainingContext.Trainings
            .AsNoTracking()
            .Where(training => training.Status == TrainingStatus.Published)
            .Join(
                trainingContext.Trainers.Where(trainer => trainer.Status != TrainerStatus.Suspended),
                training => training.TrainerId,
                trainer => trainer.Id,
                (training, trainer) => training.Id);

    // Withheld by the administration, whatever the standing of its trainer. The reason stays in
    // the row: this answers identifiers alone (ADR 0187).
    private IQueryable<TrainingId> Withheld() =>
        trainingContext.Trainings
            .AsNoTracking()
            .Where(TrainingIsWithheldSpecification.Instance.Criteria)
            .Select(training => training.Id);
}
