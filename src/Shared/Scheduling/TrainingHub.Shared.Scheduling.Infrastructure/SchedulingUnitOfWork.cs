using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure;

/// <summary>
/// Entity Framework Core implementation of <see cref="ISchedulingUnitOfWork"/>, backed by the
/// scoped <see cref="SchedulingDbContext"/> shared with the Scheduling repositories.
/// </summary>
public sealed class SchedulingUnitOfWork(SchedulingDbContext schedulingDbContext) : ISchedulingUnitOfWork
{
    /// <inheritdoc />
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => schedulingDbContext.SaveChangesAsUnitOfWorkAsync(cancellationToken);
}
