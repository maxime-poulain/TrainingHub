using Microsoft.EntityFrameworkCore;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;

/// <summary>
/// One EF Core context this host owns the schema of, as the start-up step and the probes know it.
/// </summary>
/// <remarks>
/// The step that applies or reports migrations and the readiness probes are shared code, and the
/// contexts they speak about belong to modules — so they cannot name them. Each context registers
/// one of these beside itself, through <c>AddMigratedDbContext&lt;TContext&gt;</c>, and the shared
/// code walks the registrations in the order they were made. A context registered any other way
/// would be migrated by nobody and reported by no probe, which is why a rule refuses a bare
/// <c>AddDbContext</c> (ADR 0003, ADR 0108).
/// </remarks>
/// <param name="name">The context's type name, as the logs and the probe's description print it.</param>
/// <param name="resolve">Resolves the context from a scope.</param>
public sealed class MigratedContext(string name, Func<IServiceProvider, DbContext> resolve)
{
    /// <summary>
    /// The context's type name, as the logs and the probe's description print it.
    /// </summary>
    public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>
    /// Resolves the context from the given scope.
    /// </summary>
    /// <param name="scope">The scope the caller opened; the context lives and dies with it.</param>
    /// <returns>The scoped context.</returns>
    public DbContext Resolve(IServiceProvider scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        return resolve(scope);
    }
}
