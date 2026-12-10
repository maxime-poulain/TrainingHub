namespace TrainingHub.Shared.TrainingCatalog.Application.IntegrationEvents;

/// <summary>
/// A business fact that leaves this bounded context, serialized into the outbox and delivered to
/// consumers after — and only after — the transaction that produced it has committed.
/// </summary>
/// <remarks>
/// Deliberately empty, and deliberately inheriting nothing but what a record is. A domain event is
/// an in-process notification and may lean on the messaging library; an integration event is a
/// message that is serialized, stored and read back later, possibly by another process, so it must
/// not carry an in-process contract (ADR 0002). Keeping <c>Mediator.INotification</c> off this type
/// also keeps <c>IMediator.Publish</c> unable to accept an integration event: the pre-commit bus
/// and the post-commit outbox cannot be confused, because the confusion does not compile. The
/// worker that delivers these messages gets its own handler contract instead (ADR 0024).
/// <para>
/// Closed, and that is why it is a record rather than the marker interface it used to be. The
/// events beside it are the whole set — named once in <see cref="IntegrationEventTypes"/> — and
/// C# 15 lets the compiler know it: every subtype lives in this assembly, and a switch over an
/// integration event that forgets one does not compile. The delivery worker's routing table is
/// such a switch, so a new fact with no route is a build error in the infrastructure rather than
/// an exception in a worker at three in the morning (ADR 0102).
/// </para>
/// </remarks>
public closed record IntegrationEvent;
