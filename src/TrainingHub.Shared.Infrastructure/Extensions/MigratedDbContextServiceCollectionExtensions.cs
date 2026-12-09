using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Infrastructure.Extensions;

/// <summary>
/// Registers a context together with its entry in the registry of migrated contexts.
/// </summary>
public static class MigratedDbContextServiceCollectionExtensions
{
    /// <summary>
    /// Registers <typeparamref name="TContext"/> and declares it to the start-up migration step
    /// and to the readiness probes.
    /// </summary>
    /// <remarks>
    /// The only way a context is registered in this solution. The two things it does must not come
    /// apart: a context the registry has never heard of is applied by nobody in Development,
    /// reported by nobody elsewhere, and answers no probe (ADR 0003, ADR 0108).
    /// </remarks>
    /// <typeparam name="TContext">The context to register.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Configures the context's options, with the provider at hand.</param>
    /// <returns>The same collection, so the call chains.</returns>
    public static IServiceCollection AddMigratedDbContext<TContext>(
        this IServiceCollection services,
        Action<IServiceProvider, DbContextOptionsBuilder> configure)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(configure);

        return services
            .AddDbContext<TContext>(configure)
            .AddSingleton(new MigratedContext(
                typeof(TContext).Name,
                scope => scope.GetRequiredService<TContext>()));
    }
}
