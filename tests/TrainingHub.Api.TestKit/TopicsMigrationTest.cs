using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Api.TestKit;

/// <summary>
/// The migration that moved the topics into a JSON column, run against a real SQL Server holding
/// topics in the side table it replaces.
/// </summary>
/// <remarks>
/// The one migration in this repository written by hand rather than scaffolded: EF's own proposal
/// added the column and dropped <c>TrainingTopic</c>, which would have deleted every topic ever
/// chosen without a word (ADR 0107). The suite's database is migrated empty at startup, so it proves
/// the schema and nothing about the copy. This test is where the copy is proven, in both directions,
/// on a database of its own beside the suite's — migrated to the step before, given topics the way
/// the old model stored them, then carried forward and back.
/// <para>
/// The forward half reads the result through the model rather than as text: what matters is that
/// the JSON the migration writes is the JSON the mapping reads, and only the mapping can say so.
/// </para>
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class TopicsMigrationTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource
{
    private const string BeforeTheTopicsMoved = "20261208085128_DeclareTheUniqueTitleIndex";

    /// <summary>
    /// The migration carries every topic into the column and back into the side table.
    /// </summary>
    [Fact]
    public async Task TheTopicsMigration_CarriesEveryTopicAcross_InBothDirections()
    {
        await using var context = CreateContextOnADatabaseOfItsOwn();
        var migrator = context.GetService<IMigrator>();
        var withTopics = Guid.NewGuid();
        var withoutTopics = Guid.NewGuid();

        try
        {
            await migrator.MigrateAsync(BeforeTheTopicsMoved);
            await InsertTrainingAsync(context, withTopics, "Secure design");
            await InsertTrainingAsync(context, withoutTopics, "Nothing chosen");
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO [TrainingTopic] ([Id], [Name], [TrainingId])
                VALUES (NEWID(), N'Programming', {withTopics}), (NEWID(), N'Design', {withTopics})
                """);

            await migrator.MigrateAsync();

            var topics = await context.Trainings
                .AsNoTracking()
                .ToDictionaryAsync(
                    training => training.Id.Value,
                    training => training.Topics.Select(topic => topic.Name).ToArray());
            topics[withTopics].Should().BeEquivalentTo(
                ["Design", "Programming"],
                "every row of the side table is a topic someone chose, and the migration exists to carry them");
            topics[withoutTopics].Should().BeEmpty(
                "a training with no topic gets an empty array, which the column's NOT NULL and the mapping both expect");

            await migrator.MigrateAsync(BeforeTheTopicsMoved);

            var restored = await context.Database
                .SqlQuery<string>($"SELECT [Name] AS [Value] FROM [TrainingTopic] WHERE [TrainingId] = {withTopics}")
                .ToListAsync();
            restored.Should().BeEquivalentTo(
                ["Design", "Programming"],
                "the way back must be as lossless as the way forward, or rolling back is how the topics are lost");
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    private TrainingContext CreateContextOnADatabaseOfItsOwn()
    {
        using var scope = Factory.CreateScope();
        var suiteConnectionString = scope.ServiceProvider.GetRequiredService<TrainingContext>()
            .Database.GetConnectionString();
        var connectionString = new SqlConnectionStringBuilder(suiteConnectionString)
        {
            InitialCatalog = $"TrainingHub_TopicsMigration_{Guid.NewGuid():N}",
        }.ConnectionString;

        return new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer(connectionString)
            .Options);
    }

    private static Task<int> InsertTrainingAsync(TrainingContext context, Guid id, string title) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [Training]
                ([Id], [TrainerId], [Title], [Description], [Prerequisites], [AcquiredSkills], [Status], [CreatedOn])
            VALUES
                ({id}, {Guid.NewGuid()}, {title}, N'A description.', N'None.', N'Some.', N'Published', SYSUTCDATETIME())
            """);
}
