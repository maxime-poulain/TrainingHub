using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// Raised when every occurrence of a published <see cref="TrainingSession"/> has an outcome and the
/// session becomes completed (ADR 0145).
/// </summary>
/// <remarks>
/// Raised by <see cref="TrainingSession.Complete"/>, the one way a session becomes completed. No
/// integration event leaves Scheduling for it, and no notice is sent: nothing consumes one yet.
/// </remarks>
/// <param name="TrainingSessionId">The identifier of the completed session.</param>
public sealed record TrainingSessionCompletedDomainEvent(TrainingSessionId TrainingSessionId) : IDomainEvent;
