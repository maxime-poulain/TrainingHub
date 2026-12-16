namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// Publishes an integration event to whoever consumes a bounded context's facts, through the
/// outbox of the unit of work that commits it.
/// </summary>
/// <remarks>
/// "Publish" promises hand-off, not delivery: the implementation stages the event in the
/// transactional outbox, inside the same unit of work as the state change that justified it, and a
/// worker delivers it after the commit — at-least-once, settled per consumer in a ledger keyed by
/// the message identifier (ADR 0034). The port lives in the application layer because translating a domain event into an
/// integration event is an application decision (ADR 0002), and because the application layer may
/// not touch the persistence machinery that actually writes the row
/// (<c>TheApplicationLayer_KnowsNeitherPersistenceNorHttp</c>).
/// <para>
/// Generic over the unit of work because each bounded context stages its facts in an outbox of its
/// own, written by its own save (ADR 0132): a publisher that did not say which unit of work it
/// writes through would stage a fact in a change tracker the change's save never reads. The Catalog
/// asks for <c>IIntegrationEventPublisher&lt;IUnitOfWork&gt;</c>, Scheduling for
/// <c>IIntegrationEventPublisher&lt;ISchedulingUnitOfWork&gt;</c>, and a Scheduling type may not name
/// the bare unit of work (ADR 0114), so it cannot reach the Catalog's outbox by mistake.
/// </para>
/// </remarks>
/// <typeparam name="TUnitOfWork">The unit of work whose save commits the fact.</typeparam>
public interface IIntegrationEventPublisher<TUnitOfWork>
    where TUnitOfWork : IUnitOfWork
{
    /// <summary>
    /// Stages <paramref name="integrationEvent"/> for delivery, atomically with the unit of work
    /// in progress.
    /// </summary>
    /// <param name="integrationEvent">The fact to publish.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    Task PublishAsync(IntegrationEvent integrationEvent, CancellationToken cancellationToken = default);
}
