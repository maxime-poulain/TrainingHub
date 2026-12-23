using TrainingHub.Shared.Application.IntegrationEvents;

namespace TrainingHub.Shared.Infrastructure.Outbox;

/// <summary>
/// Runs the consumers one fact is still owed to, and answers what each of them settled.
/// </summary>
/// <remarks>
/// What <see cref="OutboxProcessor"/> asks for in place of the dispatcher itself. The consumers save
/// through sessions that must not be the one the processor records their outcome with, and whoever
/// hosts the processor decides where those sessions come from: the delivery worker opens a scope
/// per message.
/// </remarks>
/// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
/// <param name="alreadyDelivered">The ledger's answer: consumers this message already reached.</param>
/// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
public delegate Task<DispatchOutcome> FactDispatch(
    IntegrationEvent integrationEvent,
    IReadOnlySet<string> alreadyDelivered,
    CancellationToken cancellationToken);
