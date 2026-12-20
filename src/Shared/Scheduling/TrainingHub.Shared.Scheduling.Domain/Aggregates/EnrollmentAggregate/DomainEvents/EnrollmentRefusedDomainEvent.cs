using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;

/// <summary>
/// The trainer refused a participant before the session began. The participant can contact the
/// trainer about the training. The motive and its explanation stay on the enrollment (ADR 0147).
/// </summary>
/// <param name="EnrollmentId">The enrollment that ended.</param>
/// <param name="TrainingSessionId">The session that recovered its seat.</param>
/// <param name="Participant">The member to notify.</param>
/// <param name="TrainerId">The trainer who refused the enrollment.</param>
/// <param name="TrainingId">The training the session offers.</param>
public sealed record EnrollmentRefusedDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingSessionId TrainingSessionId,
    UserId Participant,
    TrainerId TrainerId,
    TrainingId TrainingId) : IDomainEvent;
