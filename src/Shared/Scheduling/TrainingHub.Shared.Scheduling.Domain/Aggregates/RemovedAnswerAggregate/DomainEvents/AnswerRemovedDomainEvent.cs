using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate.DomainEvents;

/// <summary>
/// The administration removed an answer whose author is known, so they have to be warned. It does not say who they are
/// (ADR 0220).
/// </summary>
/// <param name="RemovedAnswerId">The answer removed.</param>
public sealed record AnswerRemovedDomainEvent(RemovedAnswerId RemovedAnswerId) : IDomainEvent;
