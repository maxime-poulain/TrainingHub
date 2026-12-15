using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Catalog.Infrastructure.Queries;

/// <summary>
/// The Catalog's answer to <see cref="ITrainingIndicativePriceQuery"/>: two columns of one row.
/// </summary>
/// <remarks>
/// The write model, as for the training's offer (ADR 0119): a trainer who sets a price and then
/// creates a session expects the session to start from it, and the search index would learn of the
/// price only after the outbox delivered it. An unknown identifier suggests nothing.
/// </remarks>
/// <param name="trainingContext">The Catalog's own context, the only place this fact is stored.</param>
public sealed class TrainingIndicativePriceQuery(TrainingContext trainingContext) : ITrainingIndicativePriceQuery
{
    /// <inheritdoc />
    public async Task<SuggestedTrainingPrice?> FindIndicativePriceAsync(
        Guid trainingId,
        CancellationToken cancellationToken = default)
    {
        if (trainingId == Guid.Empty)
        {
            return null;
        }

        var id = TrainingId.Create(trainingId);

        var indicativePrice = await trainingContext.Trainings
            .AsNoTracking()
            .Where(training => training.Id == id)
            .Select(training => training.IndicativePrice)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return indicativePrice is null
            ? null
            : new SuggestedTrainingPrice(indicativePrice.AmountExcludingVat, indicativePrice.VatRate);
    }
}
