using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Catalog.Infrastructure.Queries;

/// <summary>
/// Answers <see cref="ITrainingPrerequisitesQuery"/> from the Catalog's write model, one column of
/// one row.
/// </summary>
/// <remarks>
/// The write model rather than the search index, which follows a commit later and forgets a training
/// that leaves the offer. A member who asks for a seat before Scheduling closes the session to
/// newcomers (ADR 0118) would otherwise be asked nothing.
/// </remarks>
/// <param name="trainingContext">The Catalog's context, read and never written here.</param>
public sealed class TrainingPrerequisitesQuery(TrainingContext trainingContext) : ITrainingPrerequisitesQuery
{
    /// <inheritdoc />
    public async Task<string?> FindPrerequisitesAsync(Guid trainingId, CancellationToken cancellationToken = default)
    {
        if (trainingId == Guid.Empty)
        {
            return null;
        }

        var id = TrainingId.Create(trainingId);

        return await trainingContext.Trainings
            .AsNoTracking()
            .Where(training => training.Id == id)
            .Select(training => training.Prerequisites == null ? null : training.Prerequisites.Value)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
