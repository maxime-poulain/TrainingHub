using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Catalog.Infrastructure.Queries;

/// <summary>
/// Answers <see cref="ITrainingTitleQuery"/> from the Catalog's write model, in one read.
/// </summary>
/// <remarks>
/// The write model rather than the search index: a participant's enrollment outlives the offer, and
/// the title of a training withdrawn from the catalog is still what they enrolled in.
/// </remarks>
/// <param name="trainingContext">The Catalog's context, read and never written here.</param>
public sealed class TrainingTitleQuery(TrainingContext trainingContext) : ITrainingTitleQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, TrainingVisibility>> FindVisibilityAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingIds);
        var ids = trainingIds.Where(id => id != Guid.Empty).Distinct().Select(TrainingId.Create).ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, TrainingVisibility>();
        }

        var rows = await trainingContext.Trainings
            .AsNoTracking()
            .Where(training => ids.Contains(training.Id))
            .Select(training => new
            {
                training.Id,
                Withheld = training.Status == TrainingStatus.Withheld,
                OnOffer = training.Status == TrainingStatus.Published &&
                    trainingContext.Trainers.Any(owner => owner.Id == training.TrainerId && owner.Status == TrainerStatus.Active)
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(row => row.Id.Value, row => new TrainingVisibility(row.OnOffer, row.Withheld));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, string>> FindTitlesAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingIds);

        var ids = trainingIds.Where(id => id != Guid.Empty).Distinct().Select(TrainingId.Create).ToList();

        if (ids.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var titles = await trainingContext.Trainings
            .AsNoTracking()
            .Where(training => ids.Contains(training.Id))
            .Select(training => new { training.Id, Title = training.Title.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return titles.ToDictionary(entry => entry.Id.Value, entry => entry.Title);
    }
}
