using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;

/// <summary>
/// The Catalog's answer to what some trainings are called, asked by Scheduling for a member's
/// enrollments (ADR 0128).
/// </summary>
public sealed class TrainingTitleQueryTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private TrainingContext _context = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        _context = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, RowVersionWrittenByTheTest>()
            .Options);

        await _context.Database.EnsureCreatedAsync();
    }

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    /// <summary>
    /// The titles of the trainings asked for come back in one answer; an unknown training and the
    /// empty identifier are left out.
    /// </summary>
    [Fact]
    public async Task TheTitlesAskedFor_ComeBack_AndTheUnknownAreLeftOut()
    {
        var first = await ATrainingAsync("Domain-Driven Design in practice");
        var second = await ATrainingAsync("Event storming, hands on");
        var unknown = Guid.NewGuid();

        var titles = await new TrainingTitleQuery(_context).FindTitlesAsync([first, second, unknown, Guid.Empty, first]);

        titles.Should().BeEquivalentTo(new Dictionary<Guid, string>
        {
            [first] = "Domain-Driven Design in practice",
            [second] = "Event storming, hands on"
        });
    }

    /// <summary>Asking for nothing answers nothing, without a read.</summary>
    [Fact]
    public async Task AskingForNothing_AnswersNothing()
        => (await new TrainingTitleQuery(_context).FindTitlesAsync([])).Should().BeEmpty();

    private async Task<Guid> ATrainingAsync(string title)
    {
        var training = (await new TrainingBuilder().WithTitle(title).BuildAsync()).ShouldBeSuccess();
        _context.Trainings.Add(training);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        return training.Id.Value;
    }
}
