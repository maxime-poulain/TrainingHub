using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Repositories;
using TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Repositories;

/// <summary>Exercise the quota transaction around the real unit of work, including disposal without commit.</summary>
public sealed class CatalogQuotaTests
{
    /// <summary>Saving inside the quota scope is provisional until the caller commits that scope.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task LockQuota_OnlyMakesCommittedChangesVisibleToTheNextWriter(bool commit, int expectedCount)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlite(connection)
            .ReplaceService<IModelCustomizer, RowVersionWrittenByTheTest>()
            .Options;
        var trainer = new TrainerBuilder().Build();
        await using (var context = new TrainingContext(options))
        {
            await context.Database.EnsureCreatedAsync();
            context.Trainers.Add(trainer);
            await context.SaveChangesAsync();

            var writer = new TrainingRepository(context);
            await using var quota = await writer.LockQuotaAsync(trainer.Id);
            (await writer.CountForTrainerAsync(trainer.Id)).Should().Be(0);
            writer.Add(await new TrainingBuilder().WithTrainerId(trainer.Id.Value).BuildValidAsync());
            await new UnitOfWork(context).SaveChangesAsync();
            if (commit)
            {
                await quota.CommitAsync(CancellationToken.None);
            }
        }

        await using var next = new TrainingContext(options);
        var reader = new TrainingRepository(next);
        await using var nextQuota = await reader.LockQuotaAsync(trainer.Id);
        (await reader.CountForTrainerAsync(trainer.Id)).Should().Be(expectedCount);
    }
}
