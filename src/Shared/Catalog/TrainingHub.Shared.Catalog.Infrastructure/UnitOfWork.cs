using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Catalog.Infrastructure;

/// <summary>
/// Entity Framework Core implementation of <see cref="IUnitOfWork"/>, backed by the
/// scoped <see cref="TrainingContext"/> shared with the repositories.
/// </summary>
public sealed class UnitOfWork(TrainingContext trainingContext) : IUnitOfWork
{
    /// <inheritdoc />
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => trainingContext.SaveChangesAsUnitOfWorkAsync(cancellationToken);
}
