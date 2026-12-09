using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Api.Health;

/// <summary>
/// Answers whether this host's schema is current: Unhealthy while any registered context has a
/// migration the database has not seen.
/// </summary>
/// <remarks>
/// The pollable half of what ADR 0003 could only log. Outside Development that record applies no
/// migration and writes one critical line naming the pending ones — addressed to a human who may
/// be reading, at a moment nobody is. An instance whose schema is behind then reported itself
/// ready, and the first request touching a missing column failed. Readiness is addressed to the
/// machine that is already asking every few seconds and acting on the answer, so the fact belongs
/// there too (ADR 0045).
/// <para>
/// Unhealthy rather than Degraded, unlike the outbox's poison gauge: poison is evidence about work
/// already done and halts nothing, while a missing column is a promise that requests touching those
/// tables will fail. Every context is read on every poll and nothing is cached — the schema is
/// applied out of band, so this has to go green on its own when it lands, or it would reintroduce
/// the restart ADR 0003 removed the need for.
/// </para>
/// <para>
/// The count travels in the description, for the dashboard and a debugger attached to the report.
/// The migration <em>names</em> do not: <c>/health/ready</c> emits names and statuses only (ADR
/// 0037), which is why the startup log stays exactly as it is. The probe says whether; the log says
/// which.
/// </para>
/// <para>
/// Public where its four siblings are internal, and for one reason: their whole behavior belongs
/// to the dependency they wrap, so an end-to-end poll proves them. This one composes the registered
/// contexts and a description, and its failing branch is the decision the record makes — a branch no
/// integration test can reach without mutilating the migration history the whole suite shares. So
/// it is reachable by a unit test instead.
/// </para>
/// <para>
/// It names no context. The contexts belong to modules and this probe is shared, so it walks the
/// registry each context joined when it was registered, in registration order, and resolves them
/// from the scope <c>HealthCheckService</c> opens for the poll (ADR 0108).
/// </para>
/// </remarks>
/// <param name="contexts">Every context this host registered.</param>
/// <param name="scope">The scope of the poll, which the contexts are resolved from.</param>
public sealed class PendingMigrationsHealthCheck(
    IEnumerable<MigratedContext> contexts,
    IServiceProvider scope) : IHealthCheck
{
    /// <summary>
    /// Reads the pending migrations of every registered context and reports whether any remain.
    /// </summary>
    /// <param name="context">The check's registration, as the framework supplies it.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>Healthy when every schema is current, Unhealthy otherwise.</returns>
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // All of them are read before any is judged: a report naming one context and staying
        // silent about the others would send an operator to apply part of what is missing.
        var pending = new List<(string Name, int Count)>();

        foreach (var migrated in contexts)
        {
            pending.Add((migrated.Name, await PendingCountAsync(migrated.Resolve(scope), cancellationToken)));
        }

        if (pending.TrueForAll(entry => entry.Count == 0))
        {
            return HealthCheckResult.Healthy();
        }

        return HealthCheckResult.Unhealthy(
            string.Join("; ", pending.Select(entry => $"{entry.Name}: {entry.Count} pending migration(s)"))
            + ". This host does not apply them outside Development — see the startup log for their names.");
    }

    private static async Task<int> PendingCountAsync(DbContext context, CancellationToken cancellationToken) =>
        (await context.Database.GetPendingMigrationsAsync(cancellationToken)).Count();
}
