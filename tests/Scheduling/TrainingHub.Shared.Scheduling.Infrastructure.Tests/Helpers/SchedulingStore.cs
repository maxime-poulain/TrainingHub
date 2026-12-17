using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>
/// A Scheduling database that lives for one test, built from the real model.
/// </summary>
/// <remarks>
/// SQLite in memory: the answer has to come back from a database, through the mapping, and not
/// from the objects a test still holds — so every fact here writes through one session and reads
/// through another. The audit interceptor is the production one, because one fact below reads what
/// it stamped.
/// </remarks>
public sealed class SchedulingStore : IAsyncDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<SchedulingDbContext> _options;

    private SchedulingStore()
    {
        _options = new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, SchedulingModelOnSqlite>()
            .AddInterceptors(new AuditableEntitiesInterceptor(TimeProvider.System))
            .Options;
    }

    /// <summary>Opens the connection the database lives inside, and builds the schema on it.</summary>
    /// <returns>The store, empty.</returns>
    public static async Task<SchedulingStore> CreateAsync()
    {
        var store = new SchedulingStore();
        await store._connection.OpenAsync();

        await using var context = store.OpenSession();
        await context.Database.EnsureCreatedAsync();

        return store;
    }

    /// <summary>Opens a session of its own over the database, tracking nothing yet.</summary>
    /// <returns>The session.</returns>
    public SchedulingDbContext OpenSession() => new(_options);

    /// <summary>
    /// Opens a context that also runs the given interceptors, such as the one that dispatches the
    /// domain events before a save.
    /// </summary>
    /// <param name="interceptors">The interceptors to add to the store's own.</param>
    /// <returns>The context.</returns>
    public SchedulingDbContext OpenSession(params IInterceptor[] interceptors)
        => new(new DbContextOptionsBuilder<SchedulingDbContext>(_options).AddInterceptors(interceptors).Options);

    /// <summary>Changes the database behind the model's back, the way a hand edit would.</summary>
    /// <param name="sql">The statement.</param>
    /// <returns>A task that completes when the statement has run.</returns>
    public async Task ExecuteAsync(FormattableString sql)
    {
        await using var context = OpenSession();
        await context.Database.ExecuteSqlAsync(sql);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
