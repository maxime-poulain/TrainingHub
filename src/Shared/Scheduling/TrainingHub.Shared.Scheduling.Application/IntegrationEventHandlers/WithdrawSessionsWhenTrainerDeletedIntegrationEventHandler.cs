using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Answers a trainer leaving the catalog in every session of theirs, from the committed fact.
/// </summary>
/// <remarks>
/// <para>
/// A trainer leaves only with their account, which erasing is the one way to delete one
/// (ADR 0085). Nobody is left to deliver their sessions, so this is the one case where a session
/// with participants is canceled: every draft is discarded and every published session called
/// off, unless it is already over. The deletion also deletes the trainer's trainings, and their
/// deletion's own reaction may come first or second; either way a canceled session stays canceled
/// (ADR 0118).
/// </para>
/// <para>
/// It hears the trainer's deletion rather than the account's erasure because a session names its
/// trainer by the catalog's trainer, which is what this fact carries (ADR 0120).
/// </para>
/// </remarks>
public sealed class WithdrawSessionsWhenTrainerDeletedIntegrationEventHandler(
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<TrainerDeletedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawSessionsOfDeletedTrainer";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainerDeletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var trainerId = TrainerId.Create(integrationEvent.TrainerId);
        var sessions = await sessionRepository.GetByTrainerIdAsync(trainerId, cancellationToken);

        await SessionDecisions.ApplyAsync(
            sessions,
            (session, calendar) => TrainingSessionPlanningDomainService.WithdrawTrainer(
                session, calendar, TrainerWithdrawal.Final, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken,
            withdrawal: (trainerId, TrainerWithdrawal.Final, now));
    }
}
