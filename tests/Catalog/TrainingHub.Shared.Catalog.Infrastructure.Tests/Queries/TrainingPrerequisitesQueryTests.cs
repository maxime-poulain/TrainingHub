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
/// The Catalog's answer to what a training asks its participants to know, read by Scheduling before
/// a member takes a seat (ADR 0203).
/// </summary>
public sealed class TrainingPrerequisitesQueryTests : IAsyncLifetime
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

    /// <summary>The text comes back as its trainer wrote it, published or not.</summary>
    [Fact]
    public async Task ThePrerequisites_ComeBackAsTheyWereWritten()
    {
        await ATrainingAsync("Another training", "Another text");
        var training = await ATrainingAsync("Practical SQL", "Basic SQL.\nA laptop.");

        (await new TrainingPrerequisitesQuery(_context).FindPrerequisitesAsync(training))
            .Should().Be("Basic SQL.\nA laptop.");
    }

    /// <summary>A training the Catalog does not hold states nothing.</summary>
    [Fact]
    public async Task ATrainingTheCatalogDoesNotHold_StatesNothing()
    {
        await ATrainingAsync("Practical SQL", "Basic SQL");
        var query = new TrainingPrerequisitesQuery(_context);

        (await query.FindPrerequisitesAsync(Guid.NewGuid())).Should().BeNull();
        (await query.FindPrerequisitesAsync(Guid.Empty)).Should().BeNull();
    }

    /// <summary>A draft that names no prerequisites states nothing either (ADR 0226).</summary>
    [Fact]
    public async Task ADraftWithoutPrerequisites_StatesNothing()
    {
        var draft = await new TrainingBuilder().BuildDraftAsync();
        _context.Trainings.Add(draft);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        (await new TrainingPrerequisitesQuery(_context).FindPrerequisitesAsync(draft.Id.Value)).Should().BeNull();
    }

    private async Task<Guid> ATrainingAsync(string title, string prerequisites)
    {
        var training = (await new TrainingBuilder().WithTitle(title).WithPrerequisites(prerequisites).BuildAsync())
            .ShouldBeSuccess();
        _context.Trainings.Add(training);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        return training.Id.Value;
    }
}
