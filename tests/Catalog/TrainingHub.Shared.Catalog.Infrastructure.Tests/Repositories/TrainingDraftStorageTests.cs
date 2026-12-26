using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Repositories;

/// <summary>
/// A training and a draft, written by one session and read back by another (ADR 0226).
/// </summary>
/// <remarks>
/// Two sessions, so that the answer comes back through the mapping and not from the objects the
/// first one still holds. Against SQLite, for the reason the other suites in this folder give.
/// </remarks>
public sealed class TrainingDraftStorageTests : IAsyncLifetime
{
    private static readonly DateTimeOffset January =
        new DateTimeOffset(2026, 1, 5, 9, 30, 0, TimeSpan.Zero).AddTicks(1234567);

    private static readonly DateTimeOffset June = new(2026, 6, 1, 9, 0, 0, TimeSpan.Zero);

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
    /// A complete training, comes back whole with the instant of its publication, to the tick.
    /// </summary>
    [Fact]
    public async Task ACompleteTraining_ComesBackWhole_WithTheInstantOfItsPublication()
    {
        var training = await new TrainingBuilder()
            .WithTopics("Programming", "Design")
            .WithIndicativePrice(450m, 21)
            .At(January)
            .BuildValidAsync();
        await StoreAsync(training);

        var stored = await ReadAsync();

        stored.Status.Should().Be(TrainingStatus.Published);
        stored.FirstPublishedOn.Should().Be(January);
        stored.Title.Should().Be(training.Title);
        stored.Description.Should().Be(training.Description);
        stored.Prerequisites.Should().Be(training.Prerequisites);
        stored.AcquiredSkills.Should().Be(training.AcquiredSkills);
        stored.Topics.Should().Equal(training.Topics);
        stored.IndicativePrice.Should().Be(training.IndicativePrice);
    }

    /// <summary>
    /// A draft with a title alone, comes back with nothing else.
    /// </summary>
    /// <remarks>
    /// Every absent case of the row at once: the three texts, the price and the first publication
    /// are null and the topics are an empty document.
    /// </remarks>
    [Fact]
    public async Task ADraftWithATitleAlone_ComesBackWithNothingElse()
    {
        await StoreAsync(await new TrainingBuilder().WithTitle("Docker basics").BuildDraftAsync());

        var stored = await ReadAsync();

        stored.Title.Value.Should().Be("Docker basics");
        stored.Status.Should().Be(TrainingStatus.Draft);
        stored.Description.Should().BeNull();
        stored.Prerequisites.Should().BeNull();
        stored.AcquiredSkills.Should().BeNull();
        stored.IndicativePrice.Should().BeNull();
        stored.FirstPublishedOn.Should().BeNull();
        stored.Topics.Should().BeEmpty();
    }

    /// <summary>
    /// A training published again, still carries the instant of its first publication.
    /// </summary>
    [Fact]
    public async Task ATrainingPublishedAgain_StillCarriesItsFirstPublication()
    {
        var builder = new TrainingBuilder().At(January);
        await StoreAsync(await builder.BuildValidAsync());

        await using (var context = new TrainingContext(_options))
        {
            (await context.Trainings.SingleAsync()).Unpublish().ShouldBeSuccess();
            await context.SaveChangesAsync();
        }

        var draft = await ReadAsync();
        draft.Status.Should().Be(TrainingStatus.Draft);
        draft.FirstPublishedOn.Should().Be(January, "a draft that was on offer once keeps that date");

        await using (var context = new TrainingContext(_options))
        {
            (await (await context.Trainings.SingleAsync()).PublishAsync(
                June,
                builder.CreateTrainerStandingMock().Object,
                builder.CreateTrainingCounterMock().Object)).ShouldBeSuccess();
            await context.SaveChangesAsync();
        }

        var republished = await ReadAsync();
        republished.Status.Should().Be(TrainingStatus.Published);
        republished.FirstPublishedOn.Should().Be(January, "it is back, not new");
    }

    private async Task StoreAsync(Training training)
    {
        await using var context = new TrainingContext(_options);
        context.Trainings.Add(training);
        await context.SaveChangesAsync();
    }

    private async Task<Training> ReadAsync()
    {
        await using var context = new TrainingContext(_options);

        return await context.Trainings.AsNoTracking().SingleAsync();
    }
}
