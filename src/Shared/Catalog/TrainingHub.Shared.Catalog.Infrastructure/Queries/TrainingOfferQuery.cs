using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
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

        return await trainingContext.Trainings
            .AsNoTracking()
            .Where(training => training.Id == id && training.Status == TrainingStatus.Published)
            .Join(
                trainingContext.Trainers,
                training => training.TrainerId,
                trainer => trainer.Id,
                (training, trainer) => trainer.Status)
            .AnyAsync(status => status != TrainerStatus.Suspended, cancellationToken)
            .ConfigureAwait(false);
    }
}
