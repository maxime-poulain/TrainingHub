using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Catalog.Infrastructure.Queries;

/// <summary>
/// The Catalog's answer to <see cref="ITrainingOwnerAccountQuery"/>: one join, two columns read.
/// </summary>
/// <remarks>
/// A projection rather than two aggregates loaded: the asking context changes nothing here, so
/// nothing on this path needs a training or a trainer it could change (ADR 0116).
/// </remarks>
/// <param name="trainingContext">The Catalog's own context, the only place this fact is stored.</param>
public sealed class TrainingOwnerAccountQuery(TrainingContext trainingContext) : ITrainingOwnerAccountQuery
{
    /// <inheritdoc />
    public async Task<UserId?> GetOwnerAccountIdAsync(Guid trainingId, CancellationToken cancellationToken = default)
    {
        if (trainingId == Guid.Empty)
        {
            return null;
        }

        var id = TrainingId.Create(trainingId);

        return await trainingContext.Trainings
            .Where(training => training.Id == id)
            .Join(
                trainingContext.Trainers,
                training => training.TrainerId,
                trainer => trainer.Id,
                (training, trainer) => trainer.UserId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
