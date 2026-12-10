using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Moq;
using TrainingHub.Shared.Domain.Tests.Helpers;
using TrainingHub.Shared.Infrastructure.Tests.Queries;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.TrainingCatalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Repositories;

/// <summary>
/// The topics a training is filed under, written and read back through the real model.
/// </summary>
/// <remarks>
/// The domain files every training under the same sixteen <c>Topic</c> instances, so two
/// trainings naming one topic hold the very same object. While the topics were an owned entity
/// collection, that object was an identity EF Core gave to one owner at a time: two trainings
/// saved in one unit of work ended with the shared topics on the second and none on the first,
/// and nothing failed — the development seeder lost 464 of its 1,000 topic links that way. As a
/// complex collection a topic is a value again, and sharing one is no longer an event (ADR 0107).
/// <para>
/// Against SQLite, for the reason the other suites in this folder give: the answer has to come
/// back from a database, through the mapping, not from the objects the test still holds.
/// </para>
/// </remarks>
public sealed class TrainingTopicsTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private DbContextOptions<TrainingContext> _options = null!;

    /// <summary>Opens the connection the database lives inside, and builds the schema on it.</summary>
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        _options = new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, RowVersionWrittenByTheTest>()
            .Options;

        await using var context = new TrainingContext(_options);
        await context.Database.EnsureCreatedAsync();
    }

    /// <summary>Closes the connection, and with it the database.</summary>
    public async Task DisposeAsync() => await _connection.DisposeAsync();

    /// <summary>
    /// Two trainings sharing topics, saved together, each keep their topics.
    /// </summary>
    [Fact]
    public async Task TwoTrainingsSharingTopics_SavedTogether_EachKeepTheirTopics()
    {
        var trainer = Guid.NewGuid();
        var first = await TrainingAsync(trainer, "Domain Driven Design", "Programming", "Software Architecture");
        var second = await TrainingAsync(trainer, "Event Storming", "Programming", "Software Architecture");

        await using (var context = new TrainingContext(_options))
        {
            context.Trainings.AddRange(first, second);
            await context.SaveChangesAsync();
        }

        await using var reader = new TrainingContext(_options);
        var stored = await reader.Trainings.AsNoTracking().ToListAsync();

        stored.Should().HaveCount(2);
        stored.Should().AllSatisfy(training => training.Topics.Select(topic => topic.Name)
            .Should().BeEquivalentTo(["Programming", "Software Architecture"],
                $"'{training.Title.Value}' was filed under both, and sharing a value with a sibling " +
                "is not a reason to lose it"));
    }

    /// <summary>
    /// Editing the topics, replaces them on the stored training.
    /// </summary>
    /// <remarks>
    /// The collection is one value on the training's row: replacing it is an update of that row,
    /// read back whole, with nothing left over from before.
    /// </remarks>
    [Fact]
    public async Task EditingTheTopics_ReplacesThemOnTheStoredTraining()
    {
        var training = await TrainingAsync(Guid.NewGuid(), "Domain Driven Design", "Programming", "Design");

        await using (var context = new TrainingContext(_options))
        {
            context.Trainings.Add(training);
            await context.SaveChangesAsync();
        }

        await using (var context = new TrainingContext(_options))
        {
            var stored = await context.Trainings.SingleAsync();
            var edited = await stored.EditAsync(
                stored.Title,
                stored.Description,
                stored.Prerequisites,
                stored.AcquiredSkills,
                [Topic.Security],
                new Mock<IUniquenessTitleChecker>().Object);

            edited.ShouldBeSuccess();
            await context.SaveChangesAsync();
        }

        await using var reader = new TrainingContext(_options);
        var reread = await reader.Trainings.AsNoTracking().SingleAsync();

        reread.Topics.Select(topic => topic.Name).Should().Equal("Security");
    }

    private static async Task<Training> TrainingAsync(Guid trainer, string title, params string[] topics) =>
        (await new TrainingBuilder()
            .WithTrainerId(trainer)
            .WithTitle(title)
            .WithTopics(topics)
            .BuildAsync()).ShouldBeSuccess();
}
