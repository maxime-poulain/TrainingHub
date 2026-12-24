using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

/// <summary>
/// An onsite seat its member declined, or left without an answer until their own deadline. Either way they lose
/// every request they had made for the training by then (WAI-16).
/// </summary>
/// <remarks>
/// Nothing is raised when the seat was taken back from them: enrollment closed, the session was called off or began,
/// their account was erased or they could not enroll there.
/// </remarks>
/// <param name="TrainingSessionId">The session that held the seat.</param>
/// <param name="Refusal">Who declined it, and the instant that counts.</param>
public sealed record SeatOfferDeclinedDomainEvent(
    TrainingSessionId TrainingSessionId,
    DeclinedOffer Refusal) : IDomainEvent;
