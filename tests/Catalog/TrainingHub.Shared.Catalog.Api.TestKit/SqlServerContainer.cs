using DotNet.Testcontainers.Containers;
using Testcontainers.MsSql;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>The SQL Server every integration suite runs against, and how it is started.</summary>
/// <remarks>
/// The Scheduling suite compiles this file too rather than referencing the kit: the two suites stay
/// independent, and the image is still named in one place. It is the image
/// <c>docker-compose.yaml</c> starts, so a change to one belongs in the other.
/// </remarks>
internal static class SqlServerContainer
{
    private const int MaxAttempts = 5;

    /// <summary>Starts a server, and replaces it when it dies before it can answer.</summary>
    /// <remarks>
    /// SQL Server 2025 crashes in about one start out of ten while its process initializes, before
    /// the engine opens a database (microsoft/mssql-docker#974 and #977). The fix is announced for
    /// CU12, and this loop can go once the image carries it.
    /// <para>
    /// A new container each time, never the same one again: a crash leaves the files of the
    /// security subsystem half written, and a server that finds them usually dies on every later
    /// start. Only a container that stopped is replaced. A server that runs and refuses, or a test
    /// that fails, is reported as it is.
    /// </para>
    /// </remarks>
    /// <returns>The container, once its server answers. The caller disposes it.</returns>
    public static async Task<MsSqlContainer> StartAsync()
    {
        for (var attempt = 1; ; attempt++)
        {
            var container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();
            try
            {
                await container.StartAsync();
                return container;
            }
            catch (ContainerNotRunningException) when (attempt < MaxAttempts)
            {
                await container.DisposeAsync();
            }
        }
    }
}
