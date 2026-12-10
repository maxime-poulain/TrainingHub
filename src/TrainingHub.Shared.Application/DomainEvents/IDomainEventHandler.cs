using Mediator;
using TrainingHub.Shared.Domain.Common;

namespace TrainingHub.Shared.Application.DomainEvents;

/// <summary>
/// Represents a handler for a specific type of <see cref="IDomainEvent"/> within
/// a bounded context.
///
/// <para>
/// Each handler is responsible for executing specific logic when a Domain Event of a
/// corresponding type is raised. For example, an 'OrderReceivedHandler' could be an
/// IDomainEventHandler for 'OrderReceived' Domain Events, responsible for tasks such as
/// updating the order status or logging the event.
/// </para>
///
/// <para>
/// In a microservice architecture, implementing Domain Event handlers provides a modular
/// way to manage actions in response to state changes. It ensures that logic is separated
/// and only triggered when necessary, aiding in maintainability and extensibility.
/// </para>
///
/// <para>
/// Usually <see cref="IDomainEventHandler{TDomainEvent}"/> implementations reside in the
/// application layer.
/// </para>
/// </summary>
public interface IDomainEventHandler<in TDomainEvent> : INotificationHandler<TDomainEvent>
where TDomainEvent : IDomainEvent
{
}
