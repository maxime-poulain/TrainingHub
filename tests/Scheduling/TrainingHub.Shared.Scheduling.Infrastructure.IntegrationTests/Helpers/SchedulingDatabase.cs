using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Testcontainers.MsSql;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Infrastructure.Extensions;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;

/// <summary>
/// A SQL Server holding the Scheduling schema, built by the module's own registration and its own
/// migrations.
/// </summary>
/// <remarks>
/// Nothing here configures a context by hand: the services come from
/// <see cref="SchedulingServiceCollectionExtensions.AddSchedulingInfrastructure"/>, the call both
/// stacks make, and the schema comes from the migrations a host applies. What the suite proves is
/// therefore what production runs, down to the table the migrations are recorded in. One
/// container serves the whole class. A count is checked against its own baseline so earlier cases can keep their rows.
/// </remarks>
public sealed class SchedulingDatabase : IAsyncLifetime
{
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
        .Build();

    private string _connectionString = null!;
    private IHost _host = null!;

    /// <summary>Starts the server, composes the module and applies its migrations.</summary>
    /// <returns>A task that completes when the schema exists.</returns>
    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        // A database of the suite's own rather than the container's default: an application
        // schema does not belong in master, and the migration creates this one, exactly as a
        // host would on a new server.
        _connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = "TrainingHub",
        }.ConnectionString;

        _host = Compose(_ => { });

        await using var scope = OpenScope();
        await scope.ServiceProvider.GetRequiredService<SchedulingDbContext>().Database.MigrateAsync();
    }

    /// <summary>Stops the server, and the database with it.</summary>
    /// <returns>A task that completes when the container is gone.</returns>
    public async Task DisposeAsync()
    {
        _host.Dispose();
        await _container.DisposeAsync();
    }

    /// <summary>Opens a unit of work of its own: a context, its repositories, its commit.</summary>
    /// <returns>The scope the services are resolved from.</returns>
    public AsyncServiceScope OpenScope() => _host.Services.CreateAsyncScope();

    /// <summary>
    /// Composes the module over this database, with the registrations one test adds: a consumer of
    /// an integration event, for example. The host is never started, so none of its workers runs.
    /// </summary>
    /// <param name="register">Adds the test's own services.</param>
    /// <returns>The composed host, the caller's to dispose.</returns>
    public IHost Compose(Action<IServiceCollection> register)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:TrainingContext"] = _connectionString;

        // What the layers no context owns register in a host, reduced to what a save needs.
        builder.Services
            .AddSingleton(TimeProvider.System)
            .AddSingleton<AuditableEntitiesInterceptor>()
            .AddScoped<IDomainEventDispatcher, NoDomainEventDispatcher>()
            .AddScoped<DomainEventInterceptor>()
            .AddSchedulingInfrastructure(builder.Configuration);

        register(builder.Services);

        return builder.Build();
    }
}
