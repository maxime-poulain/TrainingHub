using System.Diagnostics;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;

namespace TrainingHub.Shared.Infrastructure.Outbox;

/// <summary>
/// The transactional outbox: publishes an integration event by staging its envelope in the same
/// session the business change is being saved through — the one <see cref="OutboxSession"/> hands
/// out.
/// </summary>
/// <remarks>
/// This is the whole trick, and it is deliberately small. Domain events are dispatched by the
/// interceptor during <c>SavingChangesAsync</c>, before anything is written — so a row this class
/// adds while a handler runs is swept into the very save that is in flight, exactly as the cascade
/// delete's staged deletions are. The fact and the state change that justified it become one atomic
/// commit; a save that fails takes its messages down with it. Nothing here opens a transaction,
/// because the ambient one is the point.
/// <para>
/// One instance per unit of work, over the session of the context that unit of work saves through:
/// each bounded context stages its facts in an outbox of its own (ADR 0132), and
/// <c>AddOutbox&lt;TContext, TUnitOfWork&gt;</c> is where the two are paired.
/// </para>
/// </remarks>
/// <typeparam name="TUnitOfWork">The unit of work whose save commits the staged facts.</typeparam>
public sealed class OutboxIntegrationEventPublisher<TUnitOfWork>(OutboxSession outbox, TimeProvider timeProvider)
    : IIntegrationEventPublisher<TUnitOfWork>
    where TUnitOfWork : IUnitOfWork
{
    /// <summary>
    /// Stages the event's envelope in the outbox table, atomically with the unit of work in
    /// progress.
    /// </summary>
    /// <param name="integrationEvent">The fact to publish.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        var (name, version) = IntegrationEventTypes.NameOf(integrationEvent.GetType());

        // A version-7 GUID: minted here rather than by the database because it is the delivery
        // ledger's deduplication key, and time-ordered so the clustered key follows insertion order.
        // The current activity's identifier — the W3C traceparent, since the host runs under that
        // format — rides along, so the delivery can link its own trace back to the operation that
        // committed the fact. ASP.NET Core opens an activity for every request whether or not
        // telemetry is on, which is why the stamp is not gated on anything (ADR 0097).
        var message = new OutboxMessage(
            Guid.CreateVersion7(),
            name,
            version,
            IntegrationEventSerializer.Serialize(integrationEvent),
            timeProvider.GetUtcNow().UtcDateTime,
            Activity.Current?.Id);

        outbox.Context.Set<OutboxMessage>().Add(message);

        // Adding to the change tracker is synchronous; the port stays asynchronous because
        // publishing is not promised to be a local write — that is this implementation's secret.
        return Task.CompletedTask;
    }
}
