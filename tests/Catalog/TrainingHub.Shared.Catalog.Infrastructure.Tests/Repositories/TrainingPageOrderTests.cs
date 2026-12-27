using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Repositories;
using TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Common.Pagination;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Repositories;

/// <summary>
/// The two orders trainings are paged in: the last change for the trainer who writes them, the
/// creation for the administration (ADR 0226).
/// </summary>
/// <remarks>
/// The stamps are written behind the interceptor's back, because an order is about the values a row
/// carries and not about the clock that gave them.
/// </remarks>
public sealed class TrainingPageOrderTests : IAsyncLifetime
{
    private static readonly DateTime January = new(2026, 1, 5, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime March = new(2026, 3, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime May = new(2026, 5, 1, 9, 0, 0, DateTimeKind.Utc);

    private readonly TrainerId _trainer = TrainerId.Generate();
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private TrainingContext _context = null!;

    /// <summary>Opens the connection the database lives inside, and builds the schema on it.</summary>
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        _context = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, RowVersionWrittenByTheTest>()
            .Options);

        await _context.Database.EnsureCreatedAsync();
    }

    /// <summary>Closes the context and, with the connection, the database itself.</summary>
    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    /// <summary>
    /// A trainer's page, lists the training changed last first, and one never changed by its
    /// creation.
    /// </summary>
    [Fact]
    public async Task GetPageByTrainerId_AnOlderTrainingChangedSince_ComesFirst()
    {
        await StoreAsync("Never changed", created: March);
        await StoreAsync("Older and changed", created: January, modified: May);
        await StoreAsync("Oldest of all", created: January);

        var page = await new TrainingRepository(_context).GetPageByTrainerIdAsync(_trainer, new PageRequest());

        page.Items.Select(training => training.Title.Value)
            .Should().Equal("Older and changed", "Never changed", "Oldest of all");
    }

    /// <summary>
    /// Trainings changed at the same instant, are walked page by page, each exactly once.
    /// </summary>
    /// <remarks>
    /// One of them was changed at the instant the others were created, so the tie runs across the
    /// two columns the order reads and the identifier alone settles it (ADR 0001).
    /// </remarks>
    [Fact]
    public async Task GetPageByTrainerId_TrainingsChangedAtTheSameInstant_AreEachOnExactlyOnePage()
    {
        await StoreAsync("Changed in March", created: January, modified: March);
        await StoreAsync("Created in March", created: March);
        await StoreAsync("Created in March too", created: March);

        var repository = new TrainingRepository(_context);
        List<Guid> walked = [];

        for (var number = 1; number <= 3; number++)
        {
            var page = await repository.GetPageByTrainerIdAsync(
                _trainer, new PageRequest { Page = number, PageSize = 1 });
            walked.AddRange(page.Items.Select(training => training.Id.Value));
        }

        walked.Should().OnlyHaveUniqueItems().And.HaveCount(3);
        walked.Should().BeInAscendingOrder("the identifier settles what the clock left tied");
    }

    /// <summary>
    /// The administration's page, keeps the training created last first, whatever changed since.
    /// </summary>
    [Fact]
    public async Task GetPage_ForTheAdministration_StaysNewestFirst()
    {
        await StoreAsync("Created in March", created: March);
        await StoreAsync("Older and changed", created: January, modified: May);

        var page = await new TrainingRepository(_context).GetPageAsync(null, null, new PageRequest());

        page.Items.Select(training => training.Title.Value)
            .Should().Equal("Created in March", "Older and changed");
    }

    /// <summary>
    /// The order of the last change, is one SQL Server sorts by itself.
    /// </summary>
    /// <remarks>
    /// Read from the statement rather than run, since no server is here: what is asked is that the
    /// provider the hosts use translates it, where the facts above ran on SQLite.
    /// </remarks>
    [Fact]
    public async Task LastChangedFirst_OnSqlServer_IsSortedByTheDatabase()
    {
        await using var context = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer("Server=translation-only;Database=translation-only")
            .Options);

        var statement = context.Trainings.LastChangedFirst().Skip(10).Take(10).ToQueryString();

        statement.Should().Contain(
            "ORDER BY COALESCE([t].[ModifiedOn], [t].[CreatedOn]) DESC, [t].[Id]");
        statement.Should().Contain("OFFSET");
    }

    private async Task StoreAsync(string title, DateTime created, DateTime? modified = null)
    {
        var training = await new TrainingBuilder()
            .WithTitle(title)
            .WithTrainerId(_trainer.Value)
            .BuildValidAsync();
        _context.Trainings.Add(training);
        await _context.SaveChangesAsync();

        await _context.Trainings
            .Where(stored => stored.Id == training.Id)
            .ExecuteUpdateAsync(set => set
                .SetProperty(stored => stored.CreatedOn, created)
                .SetProperty(stored => stored.ModifiedOn, modified));
        _context.ChangeTracker.Clear();
    }
}
