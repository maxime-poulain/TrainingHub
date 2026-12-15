using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;

/// <summary>
/// The third question Scheduling asks the Catalog: the price a training suggests (ADR 0125).
/// </summary>
/// <remarks>
/// Against SQLite, because the answer is a nullable complex property projected on its own: a fake
/// would answer in LINQ to objects and prove nothing about reading two nullable columns back as no
/// price at all.
/// </remarks>
public sealed class TrainingIndicativePriceQueryTests : IAsyncLifetime
{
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

    /// <summary>A training that suggests a price answers it, in plain numbers.</summary>
    [Fact]
    public async Task ATrainingThatSuggestsAPrice_AnswersIt()
    {
        var trainingId = await ATrainingAsync(new TrainingBuilder().WithIndicativePrice(450m, 21));

        (await FindAsync(trainingId)).Should().Be(new SuggestedTrainingPrice(450m, 21));
    }

    /// <summary>A training that suggests nothing answers nothing, not a price of zero.</summary>
    [Fact]
    public async Task ATrainingThatSuggestsNothing_AnswersNothing()
    {
        var trainingId = await ATrainingAsync(new TrainingBuilder());

        (await FindAsync(trainingId)).Should().BeNull();
    }

    /// <summary>An identifier no training answers to suggests nothing.</summary>
    [Fact]
    public async Task AnUnknownTraining_AnswersNothing()
        => (await FindAsync(Guid.NewGuid())).Should().BeNull();

    /// <summary>The empty identifier is answered without a query.</summary>
    [Fact]
    public async Task TheEmptyIdentifier_AnswersNothing()
        => (await FindAsync(Guid.Empty)).Should().BeNull();

    private async Task<Guid> ATrainingAsync(TrainingBuilder builder)
    {
        var training = (await builder.BuildAsync()).ShouldBeSuccess();
        _context.Trainings.Add(training);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        return training.Id.Value;
    }

    private Task<SuggestedTrainingPrice?> FindAsync(Guid trainingId)
        => new TrainingIndicativePriceQuery(_context).FindIndicativePriceAsync(trainingId);
}
