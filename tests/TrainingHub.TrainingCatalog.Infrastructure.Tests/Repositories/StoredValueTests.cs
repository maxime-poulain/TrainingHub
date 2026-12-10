using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Domain.Tests.Helpers;
using TrainingHub.Shared.Domain.TrainingCatalog.Tests.Helpers;
using TrainingHub.TrainingCatalog.Infrastructure.Tests.Queries;
using TrainingHub.TrainingCatalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.TrainingCatalog.Infrastructure.Tests.Repositories;

/// <summary>
/// What reading a stored column the domain refuses does, through the real model.
/// </summary>
/// <remarks>
/// The converters of the training's three texts used to answer <see langword="null"/> for a value
/// their factory refused, and the training came back holding a null its type says it cannot hold.
/// They now fail the read, naming the column (ADR 0107). Against SQLite, so the value really
/// comes back from a database through the converter rather than from an object the test built.
/// </remarks>
public sealed class StoredValueTests : IAsyncLifetime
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
    /// A stored description the domain refuses, fails the read and names the column.
    /// </summary>
    [Fact]
    public async Task AStoredDescriptionTheDomainRefuses_FailsTheRead_NamingTheColumn()
    {
        var training = (await new TrainingBuilder().BuildAsync()).ShouldBeSuccess();

        await using (var context = new TrainingContext(_options))
        {
            context.Trainings.Add(training);
            await context.SaveChangesAsync();
            await context.Database.ExecuteSqlAsync($"UPDATE [Training] SET [Description] = ''");
        }

        await using var reader = new TrainingContext(_options);
        var read = () => reader.Trainings.AsNoTracking().SingleAsync();

        (await read.Should().ThrowAsync<InvalidOperationException>(
                "a training holding a null description its type says it cannot hold is a defect "
                + "that surfaces far from the row that caused it"))
            .WithMessage("*Description*");
    }
}
