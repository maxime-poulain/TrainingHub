using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Answers the deletion of a training in every session of it, from the committed fact.
/// </summary>
/// <remarks>
/// The training is gone for good, so the withdrawal is final: a session with participants is
/// still delivered and takes nobody new, a published one with nobody in it is canceled, and a draft
/// is discarded. No session can be created for it afterwards either — that needs no reaction,
/// because the catalog answers that it knows no such training (ADR 0116, ADR 0118).
/// </remarks>
public sealed class WithdrawSessionsWhenTrainingDeletedIntegrationEventHandler(
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<TrainingDeletedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawSessionsOfDeletedTraining";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingDeletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var sessions = await sessionRepository.GetByTrainingIdAsync(
            TrainingId.Create(integrationEvent.TrainingId), cancellationToken);

        await SessionDecisions.ApplyAsync(
            sessions,
            (session, calendar) => TrainingSessionPlanningDomainService.WithdrawTraining(
                session, calendar, TrainingWithdrawal.Final, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken);
    }
}
