using System.Globalization;
using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Search;
using Xunit;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// The migration that turned unpublished trainings into drafts, run against a real SQL Server
/// holding trainings the former model stored (ADR 0226).
/// </summary>
/// <remarks>
/// On a database of its own beside the suite's, like <see cref="TopicsMigrationTest{TFactory}"/>:
/// the suite's is migrated empty at startup, so it proves the schema and nothing about the rows.
/// The way forward is read through the model, because what matters is that the mapping understands
/// what the migration wrote. The way back is read as text, because the model that understood those
/// rows is gone.
/// </remarks>
/// <typeparam name="TFactory">The suite's fixture.</typeparam>
public abstract class DraftsMigrationTest<TFactory>(TFactory factory) : IntegrationTest<TFactory>(factory)
    where TFactory : IResettableDatabase, IHttpClientSource, IServiceScopeSource
{
    private const string BeforeDraftsExisted = "20261218164951_DeclareTheTitlesCollation";

    private const string WithDrafts = "20261226230255_KeepUnfinishedTrainingsAsDrafts";

    // Every digit a column of precision seven keeps, so a truncation on the way shows.
    private static readonly DateTime Created =
        DateTime.Parse("2026-03-04T05:06:07.1234567", CultureInfo.InvariantCulture);

    /// <summary>
    /// An unpublished training becomes a draft with all its content, the other statuses stay, and
    /// every training is dated by its creation.
    /// </summary>
    [Fact]
    public async Task TheDraftsMigration_OnTrainingsStoredBefore_MakesDraftsOfTheUnpublished_AndDatesThemAll()
    {
        await using var context = CreateContextOnADatabaseOfItsOwn();
        var migrator = context.GetService<IMigrator>();
        var published = Guid.NewGuid();
        var unpublished = Guid.NewGuid();
        var withheld = Guid.NewGuid();

        try
        {
            await migrator.MigrateAsync(BeforeDraftsExisted);
            await InsertTrainingAsync(context, published, "Kept on offer", "Published");
            await InsertTrainingAsync(context, unpublished, "Taken back", "Unpublished");
            await InsertTrainingAsync(context, withheld, "Kept back", "Withheld");
            await InsertEntryAsync(context, published, "Kept on offer");

            await migrator.MigrateAsync(WithDrafts);

            var trainings = await context.Trainings.AsNoTracking().ToListAsync();
            trainings.Select(training => (training.Id.Value, training.Status)).Should().BeEquivalentTo(
            [
                (published, TrainingStatus.Published),
                (unpublished, TrainingStatus.Draft),
                (withheld, TrainingStatus.Withheld),
            ]);
            trainings.Should().AllSatisfy(training =>
            {
                training.FirstPublishedOn.Should().Be(
                    new DateTimeOffset(Created, TimeSpan.Zero),
                    "a training of the former model was published the moment it was created");
                training.Description!.Value.Should().Be("A description.");
                training.Prerequisites!.Value.Should().Be("None.");
                training.AcquiredSkills!.Value.Should().Be("Some.");
                training.Topics.Should().ContainSingle().Which.Should().Be(Topic.Programming);
            });
            trainings.Single(training => training.Id == TrainingId.Create(withheld))
                .WithholdingReason!.Value.Should().Be("Prohibited content.");

            var entry = await context.Set<TrainingSearchEntry>().AsNoTracking().SingleAsync();
            entry.FirstPublishedOnUtc.Should().Be(Created, "the training keeps its place among the newest");
        }
        finally
        {
            await context.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>
    /// The way back restores the former word and dates, and gives an unfinished draft the texts the
    /// former model requires, so that no row makes it fail.
    /// </summary>
    [Fact]
    public async Task TheDraftsMigration_TakenBack_KeepsEveryRow_WhateverADraftHadLeftOut()
    {
        await using var context = CreateContextOnADatabaseOfItsOwn();
        var migrator = context.GetService<IMigrator>();
        var titleOnly = Guid.NewGuid();
        var publishedLate = Guid.NewGuid();
        var alreadyDeleted = Guid.NewGuid();

        try
        {
            await migrator.MigrateAsync(WithDrafts);
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO [Training]
                    ([Id], [TrainerId], [Title], [Description], [Status], [Topics], [FirstPublishedOn], [CreatedOn])
                VALUES
                    ({titleOnly}, {Guid.NewGuid()}, N'Docker basics', NULL, N'Draft', N'[]', NULL, {Created}),
                    ({publishedLate}, {Guid.NewGuid()}, N'Published late', N'A description.', N'Withheld', N'[]',
                        TODATETIMEOFFSET(DATEADD(month, 5, {Created}), '+00:00'), {Created});

                INSERT INTO [TrainingSearchEntry]
                    ([TrainingId], [TrainerId], [Title], [FirstPublishedOnUtc], [IsPublished], [IsTrainerHidden])
                VALUES
                    ({titleOnly}, {Guid.NewGuid()}, N'Docker basics', NULL, 0, 0),
                    ({publishedLate}, {Guid.NewGuid()}, N'Published late', DATEADD(month, 5, {Created}), 0, 0),
                    ({alreadyDeleted}, {Guid.NewGuid()}, N'Deleted since', NULL, 0, 0);
                """);

            await migrator.MigrateAsync(BeforeDraftsExisted);

            var trainings = await context.Database
                .SqlQuery<StoredTraining>(
                    $"SELECT [Id], [Status], [Description], [Prerequisites], [AcquiredSkills] FROM [Training]")
                .ToListAsync();
            trainings.Should().BeEquivalentTo(
            [
                new StoredTraining(
                    titleOnly, "Unpublished", "To be completed.", "To be completed.", "To be completed."),
                new StoredTraining(
                    publishedLate, "Withheld", "A description.", "To be completed.", "To be completed."),
            ]);

            var dates = await context.Database
                .SqlQuery<StoredEntry>($"SELECT [TrainingId], [CreatedOnUtc] FROM [TrainingSearchEntry]")
                .ToDictionaryAsync(entry => entry.TrainingId, entry => entry.CreatedOnUtc);
            dates[titleOnly].Should().Be(Created);
            dates[publishedLate].Should().Be(Created, "the former index is dated by the creation");
            dates.Should().ContainKey(alreadyDeleted, "an entry waiting for its removal must not stop the way back");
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
            InitialCatalog = $"TrainingHub_DraftsMigration_{Guid.NewGuid():N}",
        }.ConnectionString;

        return new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer(connectionString)
            .Options);
    }

    private static Task<int> InsertTrainingAsync(TrainingContext context, Guid id, string title, string status)
    {
        var reason = status == "Withheld" ? "Prohibited content." : null;

        return context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [Training]
                ([Id], [TrainerId], [Title], [Description], [Prerequisites], [AcquiredSkills], [Status],
                 [WithholdingReason], [Topics], [CreatedOn])
            VALUES
                ({id}, {Guid.NewGuid()}, {title}, N'A description.', N'None.', N'Some.', {status},
                 {reason}, {"""[{"Name":"Programming"}]"""}, {Created})
            """);
    }

    private static Task<int> InsertEntryAsync(TrainingContext context, Guid trainingId, string title) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO [TrainingSearchEntry]
                ([TrainingId], [TrainerId], [Title], [CreatedOnUtc], [IsPublished], [IsTrainerHidden])
            VALUES
                ({trainingId}, {Guid.NewGuid()}, {title}, {Created}, 1, 0)
            """);

    private sealed record StoredTraining(
        Guid Id, string Status, string Description, string Prerequisites, string AcquiredSkills);

    private sealed record StoredEntry(Guid TrainingId, DateTime CreatedOnUtc);
}
