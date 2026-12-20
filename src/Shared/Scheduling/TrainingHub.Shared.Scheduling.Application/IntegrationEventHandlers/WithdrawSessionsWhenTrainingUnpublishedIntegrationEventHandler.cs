using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Answers a training taken off the offer by its trainer in every session of it, from the committed fact.
/// </summary>
/// <remarks>
/// The trainer may publish it again, so the withdrawal is reversible: drafts wait for it, while a
/// published session with participants is kept for them and one with nobody in it is canceled
/// (ADR 0118).
/// </remarks>
public sealed class WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler(
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IIntegrationEventHandler<TrainingUnpublishedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawSessionsOfUnpublishedTraining";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingUnpublishedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var sessions = await sessionRepository.GetByTrainingIdAsync(
            TrainingId.Create(integrationEvent.TrainingId), cancellationToken);

        // A replay sees the committed flag. Only the transition caused by this unpublication
        // belongs to this notice, even though deletion and moderation can keep sessions too.
        var candidates = sessions.Where(session => !session.KeptForItsParticipants).ToList();

        await SessionDecisions.ApplyAsync(
            sessions,
            (session, calendar) => TrainingSessionPlanningDomainService.WithdrawTraining(
                session, calendar, TrainingWithdrawal.Reversible, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken,
            beforeCommit: token => PublishMaintainedAsync(candidates, token));
    }

    private async Task PublishMaintainedAsync(IEnumerable<TrainingSession> candidates, CancellationToken cancellationToken)
    {
        foreach (var session in candidates.Where(candidate => candidate.KeptForItsParticipants))
        {
            await publisher.PublishAsync(new TrainingSessionMaintainedIntegrationEvent(session.Id.Value), cancellationToken);
        }
    }
}
