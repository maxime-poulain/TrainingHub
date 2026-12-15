using System.Linq.Expressions;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Application.Dtos.Training;
using TrainingHub.Shared.Catalog.Application.Projections;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Repositories;

/// <summary>
/// A training's indicative price, written and read back through the real model (ADR 0125).
/// </summary>
/// <remarks>
/// Two nullable columns of one complex property: a price comes back whole, and no price comes
/// back as none rather than as a free training. Read through the projection's own helper as well,
/// handed the complex property by EF Core, because the CQRS readers never see the aggregate.
/// </remarks>
public sealed class TrainingIndicativePriceStorageTests : IAsyncLifetime
{
    // The price's member of the readers' projection, alone: the whole one reads the topics through
    // an APPLY, which SQLite cannot run, and the integration suites read it on SQL Server.
    private static readonly Expression<Func<Training, TrainingIndicativePriceDto?>> ThroughTheReaders =
        training => training.IndicativePrice.ToIndicativePriceDto();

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
    /// A suggested price is read back whole, by the aggregate and by the projection.
    /// </summary>
    [Fact]
    public async Task ASuggestedPrice_IsReadBackWhole()
    {
        await StoreAsync(new TrainingBuilder().WithTitle("Priced Training").WithIndicativePrice(450m, 21));

        await using var reader = new TrainingContext(_options);
        var stored = await reader.Trainings.AsNoTracking().SingleAsync();
        var projected = await reader.Trainings.AsNoTracking().Select(ThroughTheReaders).SingleAsync();

        stored.IndicativePrice!.AmountExcludingVat.Should().Be(450m);
        stored.IndicativePrice.VatRate.Should().Be(21);
        projected!.AmountExcludingVat.Should().Be(450m);
        projected.VatRate.Should().Be(21);
        projected.AmountIncludingVat.Should().Be(544.50m);
    }

    /// <summary>
    /// No suggested price is read back as none, not as a price of zero.
    /// </summary>
    [Fact]
    public async Task NoSuggestedPrice_IsReadBackAsNone()
    {
        await StoreAsync(new TrainingBuilder().WithTitle("Unpriced Training"));

        await using var reader = new TrainingContext(_options);
        var stored = await reader.Trainings.AsNoTracking().SingleAsync();
        var projected = await reader.Trainings.AsNoTracking().Select(ThroughTheReaders).SingleAsync();

        stored.IndicativePrice.Should().BeNull();
        projected.Should().BeNull("a training nobody priced is not a free training");
    }

    private async Task StoreAsync(TrainingBuilder builder)
    {
        var training = (await builder.BuildAsync()).ShouldBeSuccess();

        await using var context = new TrainingContext(_options);
        context.Trainings.Add(training);
        await context.SaveChangesAsync();
    }
}
