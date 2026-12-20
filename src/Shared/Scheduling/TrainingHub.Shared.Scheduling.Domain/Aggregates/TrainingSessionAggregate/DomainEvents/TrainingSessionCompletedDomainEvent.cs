using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// Raised when every occurrence of a published <see cref="TrainingSession"/> has an outcome and the
/// session becomes completed (ADR 0145).
/// </summary>
/// <remarks>
/// Raised by <see cref="TrainingSession.Complete"/>. Scheduling announces the session identifier
/// alone for the thank-you email (ADR 0180).
/// </remarks>
/// <param name="TrainingSessionId">The identifier of the completed session.</param>
public sealed record TrainingSessionCompletedDomainEvent(TrainingSessionId TrainingSessionId) : IDomainEvent;
