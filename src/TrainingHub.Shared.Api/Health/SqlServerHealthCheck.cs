using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Api.Health;

/// <summary>
/// Answers whether the database answers: one connection, opened and closed.
/// </summary>
/// <remarks>
/// <c>CanConnectAsync</c> is the whole probe — the EF health-check package exists to wrap this one
/// line in an extension method, which is why ADR 0037 declines it. The context is resolved from
/// the poll's own scope: <c>HealthCheckService</c> runs every check inside a DI scope of its own,
/// so this borrows a connection exactly the way a request would and holds nothing between polls.
/// <para>
/// The first registered context is the one asked, and it speaks for all of them: every context of
/// this solution binds the same database, which is the condition its two cross-context
/// transactions already rest on (ADR 0040). The probe names none of them, because they belong to
/// modules and it does not (ADR 0108).
/// </para>
/// </remarks>
internal sealed class SqlServerHealthCheck(
    IEnumerable<MigratedContext> contexts,
    IServiceProvider scope) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        await contexts.First().Resolve(scope).Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The database did not answer a connection.");
}
