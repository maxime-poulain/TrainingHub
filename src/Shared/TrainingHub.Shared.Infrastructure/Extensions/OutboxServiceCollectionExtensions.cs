using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Outbox;
using TrainingHub.Shared.Infrastructure.Outbox;

namespace TrainingHub.Shared.Infrastructure.Extensions;

/// <summary>
/// Registers a transactional outbox over the context of the module that owns the unit of work.
/// </summary>
public static class OutboxServiceCollectionExtensions
{
    /// <summary>
    /// Registers one context's outbox: the session it works through, the publisher its unit of work
    /// stages facts with, and the worker that drains it; and, with the first outbox, what every
    /// outbox shares: the options, the dispatcher and the operator surface.
    /// </summary>
    /// <remarks>
    /// The outbox classes take an <see cref="OutboxSession"/>, and this method is the one place
    /// that says which context it wraps. The module that owns that context calls it, and its model
    /// must call <c>ApplyOutbox()</c> — the two halves of hosting the outbox (ADR 0109). Each
    /// bounded context hosts one, paired here with the unit of work whose save commits its facts
    /// (ADR 0132): the publisher is registered as
    /// <c>IIntegrationEventPublisher&lt;TUnitOfWork&gt;</c>, so a handler asks for the outbox of the
    /// unit of work it belongs to by naming that unit of work.
    /// </remarks>
    /// <typeparam name="TContext">The context that maps the outbox tables and commits the facts.</typeparam>
    /// <typeparam name="TUnitOfWork">The unit of work that saves through <typeparamref name="TContext"/>.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration the outbox section is read from.</param>
    /// <returns>The same collection, so the call chains.</returns>
    public static IServiceCollection AddOutbox<TContext, TUnitOfWork>(
        this IServiceCollection services,
        IConfiguration configuration)
        where TContext : DbContext
        where TUnitOfWork : IUnitOfWork
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return services
            .AddSharedOutbox(configuration)
            // Scoped like the context it wraps, and resolved from the same scope: the session is
            // the very instance the request's unit of work saves through. Added, never replaced,
            // so the operator surface and the health probe receive every outbox of the host.
            .AddScoped(serviceProvider => new OutboxSession(serviceProvider.GetRequiredService<TContext>()))
            // Scoped like the session it stages rows into: the publisher must share the unit of
            // work of the save that is dispatching the domain events (ADR 0002).
            .AddScoped<IIntegrationEventPublisher<TUnitOfWork>>(serviceProvider =>
                new OutboxIntegrationEventPublisher<TUnitOfWork>(
                    new OutboxSession(serviceProvider.GetRequiredService<TContext>()),
                    serviceProvider.GetRequiredService<TimeProvider>()))
            // The outbox's read side (ADR 0025, hardened per ADR 0033): one worker per outbox,
            // which scopes a processor per batch over its own context, and the consumers of each
            // message apart from it.
            .AddHostedService<OutboxDeliveryWorker<TContext>>();
    }

    // What every outbox of the host shares, registered once whichever context comes first.
    private static IServiceCollection AddSharedOutbox(this IServiceCollection services, IConfiguration configuration)
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(IntegrationEventDispatcher)))
        {
            return services;
        }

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

        // The dispatcher that routes a fact to its consumers, whichever outbox it was staged in.
        // The consumers themselves are registered by whoever owns them.
        services.AddScoped<IntegrationEventDispatcher>();

        // The outbox's operator surface (ADR 0061), one over every outbox. Scoped for the same
        // reason as the sessions: it reads and writes the delivery tables through the request's
        // own contexts.
        services.AddScoped<IOutboxOperations, OutboxOperations>();

        return services;
    }
}
