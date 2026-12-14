using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Answers the transfer of a training in the sessions of its former owners, from the committed
/// fact.
/// </summary>
/// <remarks>
/// <para>
/// A session never changes trainer, so the former owner keeps delivering the sessions that have
/// participants, and they take nobody new; the rest is canceled or discarded, because the training
/// is no longer theirs to deliver. The new owner plans sessions of their own (ADR 0118).
/// </para>
/// <para>
/// Whose the training is now is asked of the catalog when the fact is delivered rather than read
/// from the fact: a later transfer may have moved it again. Asked at delivery, it spares a session
/// the new owner created in the meantime, and the sessions of a trainer the training came back to
/// (ADR 0116, ADR 0120).
/// </para>
/// </remarks>
public sealed class WithdrawSessionsWhenTrainingTransferredIntegrationEventHandler(
    ITrainingOwnerQuery trainingOwnerQuery,
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<TrainingTransferredIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawSessionsOfTransferredTraining";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingTransferredIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var ownerId = await trainingOwnerQuery.GetOwnerIdAsync(integrationEvent.TrainingId, cancellationToken);
        var owner = ownerId is null ? null : TrainerId.Create(ownerId.Value);
        var sessions = await sessionRepository.GetByTrainingIdAsync(
            TrainingId.Create(integrationEvent.TrainingId), cancellationToken);

        await SessionDecisions.ApplyAsync(
            [.. sessions.Where(session => session.TrainerId != owner)],
            (session, calendar) => TrainingSessionPlanningDomainService.WithdrawTraining(
                session, calendar, TrainingWithdrawal.Final, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken);
    }
}
