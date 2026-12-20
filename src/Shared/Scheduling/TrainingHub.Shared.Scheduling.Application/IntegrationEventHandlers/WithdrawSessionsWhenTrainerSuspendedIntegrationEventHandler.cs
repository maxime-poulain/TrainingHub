using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Answers the suspension of a trainer in every session of theirs, from the committed fact.
/// </summary>
/// <remarks>
/// <para>
/// A suspended trainer delivers nothing, so every published session of theirs is called off,
/// whoever enrolled, unless it is already over: the participants are owed a notice and a refund,
/// which belong to a context this platform does not have yet. Their drafts are kept, hours and
/// all, for the trainer to publish once reinstated — which the suspension already forbids while it
/// lasts (ADR 0053). A reinstatement brings no canceled session back, so the reinstatement's fact
/// has no reaction here.
/// </para>
/// <para>
/// The fact names the trainer by the catalog's identifier, which is the one a session holds
/// (ADR 0120), so it is used as it is.
/// </para>
/// </remarks>
public sealed class WithdrawSessionsWhenTrainerSuspendedIntegrationEventHandler(
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<TrainerSuspendedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawSessionsOfSuspendedTrainer";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainerSuspendedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var trainerId = TrainerId.Create(integrationEvent.TrainerId);
        var sessions = await sessionRepository.GetByTrainerIdAsync(trainerId, cancellationToken);

        await SessionDecisions.ApplyAsync(
            sessions,
            (session, calendar) => TrainingSessionPlanningDomainService.WithdrawTrainer(
                session, calendar, TrainerWithdrawal.Reversible, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken,
            withdrawal: (trainerId, TrainerWithdrawal.Reversible, now));
    }
}
