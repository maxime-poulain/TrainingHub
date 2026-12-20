using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Catalog.Infrastructure.Queries;

/// <summary>The account representing a colleague who can teach.</summary>
public sealed class ActiveTrainerAccountQuery(TrainingContext context) : IActiveTrainerAccountQuery
{
    /// <inheritdoc />
    public async Task<Guid?> FindAsync(Guid trainerId, CancellationToken cancellationToken)
    {
        var id = TrainerId.Create(trainerId);
        var account = await context.Trainers.AsNoTracking()
            .Where(item => item.Id == id && item.Status == TrainerStatus.Active)
            .Select(item => item.UserId).SingleOrDefaultAsync(cancellationToken);
        return account?.Value;
    }
}
