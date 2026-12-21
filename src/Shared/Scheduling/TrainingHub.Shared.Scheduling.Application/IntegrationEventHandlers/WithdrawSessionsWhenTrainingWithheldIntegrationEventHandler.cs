using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Answers a training withheld by the administration in every session of it, from the committed fact.
/// </summary>
/// <remarks>
/// The administration may release it, so the withdrawal is reversible, exactly as when its trainer
/// unpublishes it: drafts wait, a session with participants is kept for them, and one with nobody
/// in it is canceled (ADR 0118). The participants of a session this first keeps are told that it
/// continues, as they are after an unpublication, and never why: the reason on the fact is read
/// by nothing here (NOT-12, ADR 0187).
/// </remarks>
public sealed class WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler(
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IIntegrationEventHandler<TrainingWithheldIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawSessionsOfWithheldTraining";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingWithheldIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var sessions = await sessionRepository.GetByTrainingIdAsync(
            TrainingId.Create(integrationEvent.TrainingId), cancellationToken);

        await SessionDecisions.WithdrawTrainingReversiblyAsync(
            sessions, now, sessionRepository, calendarRepository, unitOfWork, publisher, cancellationToken);
    }
}
