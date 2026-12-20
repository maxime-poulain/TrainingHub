using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;

/// <summary>Participant history resolves the account behind each author before asking Identity for names.</summary>
public sealed class TrainerAccountQueryTests
{
    /// <summary>Repeated and missing authors leave only the requested trainers who still exist.</summary>
    [Fact]
    public async Task HistoryResolvesOnlyItsAuthorsWithoutReadingContactDetails()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlite(connection)
            .ReplaceService<IModelCustomizer, RowVersionWrittenByTheTest>()
            .Options;
        var first = new TrainerBuilder().Build();
        var second = new TrainerBuilder().Build();
        await using (var writer = new TrainingContext(options))
        {
            await writer.Database.EnsureCreatedAsync();
            writer.Trainers.AddRange(first, second, new TrainerBuilder().Build());
            await writer.SaveChangesAsync();
        }

        await using var reader = new TrainingContext(options);
        // No Identity schema. Resolving the author IDs must never fetch notification addresses.
        await using var identity = new TrainingIdentityDbContext(
            new DbContextOptionsBuilder<TrainingIdentityDbContext>().UseSqlite("DataSource=:memory:").Options);
        var authors = await new TrainerAccountQuery(reader, identity).FindAccountIdsAsync(
            [first.Id.Value, Guid.NewGuid(), second.Id.Value, first.Id.Value], CancellationToken.None);

        authors.Should().HaveCount(2);
        authors[first.Id.Value].Should().Be(first.UserId.Value);
        authors[second.Id.Value].Should().Be(second.UserId.Value);
        reader.ChangeTracker.Entries().Should().BeEmpty();
    }
}
