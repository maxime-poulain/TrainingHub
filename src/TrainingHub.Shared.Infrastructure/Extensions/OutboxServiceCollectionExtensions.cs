using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Outbox;
using TrainingHub.Shared.Infrastructure.Outbox;

namespace TrainingHub.Shared.Infrastructure.Extensions;

/// <summary>
/// Registers the transactional outbox over the context of the module that owns the unit of work.
/// </summary>
public static class OutboxServiceCollectionExtensions
{
    /// <summary>
    /// Registers the outbox: its options, the session it works through, the publisher, the
    /// processor, the dispatcher, the operator surface and the delivery worker.
    /// </summary>
    /// <remarks>
    /// Generic over the context and over nothing else: the outbox classes take an
    /// <see cref="OutboxSession"/>, and this method is the one place that says which context it
    /// wraps. The module that owns that context calls it, and its model must call
    /// <c>ApplyOutbox()</c> — the two halves of hosting the outbox (ADR 0108).
    /// </remarks>
    /// <typeparam name="TContext">The context that maps the outbox tables and commits the facts.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the outbox section is read from.</param>
    /// <returns>The same collection, so the call chains.</returns>
    public static IServiceCollection AddOutbox<TContext>(
        this IServiceCollection services,
        IConfiguration configuration)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(configuration);

        // Every outbox knob is checked positive before the host serves anything, in the mold of
        // SmtpOptions and ObjectStorageOptions: fail at start-up rather than on the first drain.
        // The defaults all pass, so a host with no section keeps starting (ADR 0033).
        services.AddOptions<OutboxOptions>()
            .Bind(configuration.GetSection(OutboxOptions.SectionName))
            .Validate(
                outbox => outbox.PollInterval > TimeSpan.Zero,
                $"'{OutboxOptions.SectionName}:{nameof(OutboxOptions.PollInterval)}' must be positive.")
            .Validate(
                outbox => outbox.BatchSize > 0,
                $"'{OutboxOptions.SectionName}:{nameof(OutboxOptions.BatchSize)}' must be positive.")
            .Validate(
                outbox => outbox.MaxAttempts > 0,
                $"'{OutboxOptions.SectionName}:{nameof(OutboxOptions.MaxAttempts)}' must be positive.")
            .Validate(
                outbox => outbox.LeaseDuration > TimeSpan.Zero,
                $"'{OutboxOptions.SectionName}:{nameof(OutboxOptions.LeaseDuration)}' must be positive.")
            .Validate(
                outbox => outbox.RetryDelay > TimeSpan.Zero,
                $"'{OutboxOptions.SectionName}:{nameof(OutboxOptions.RetryDelay)}' must be positive.")
            .Validate(
                outbox => outbox.RetentionPeriod > TimeSpan.Zero,
                $"'{OutboxOptions.SectionName}:{nameof(OutboxOptions.RetentionPeriod)}' must be positive.")
            .ValidateOnStart();

        return services
            // Scoped like the context it wraps, and resolved from the same scope: the session is
            // the very instance the request's unit of work saves through.
            .AddScoped(serviceProvider => new OutboxSession(serviceProvider.GetRequiredService<TContext>()))
            // Scoped like the session it stages rows into: the publisher must share the unit of
            // work of the save that is dispatching the domain events (ADR 0002).
            .AddScoped<IIntegrationEventPublisher, OutboxIntegrationEventPublisher>()
            // The outbox's read side (ADR 0025, hardened per ADR 0033): the worker each host
            // runs, the processor it scopes per batch, and the dispatcher that routes a fact to
            // its consumers. The consumers themselves are registered by whoever owns them.
            .AddScoped<OutboxProcessor>()
            .AddScoped<IntegrationEventDispatcher>()
            // The outbox's operator surface (ADR 0061). Scoped for the same reason: it reads and
            // writes the delivery table through the request's own session.
            .AddScoped<IOutboxOperations, OutboxOperations>()
            .AddHostedService<OutboxDeliveryWorker>();
    }
}
