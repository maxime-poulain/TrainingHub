using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Answers the erasure of a trainer's account in every session of theirs, from the committed fact.
/// </summary>
/// <remarks>
/// Nobody is left to deliver them, so this is the one case where a session with participants is
/// canceled: every draft is discarded and every published session called off, unless it is already
/// over. The erasure also deletes the trainer's trainings, and the deletion's own reaction may come
/// first or second; either way a canceled session stays canceled (ADR 0118).
/// </remarks>
public sealed class WithdrawSessionsWhenAccountErasedIntegrationEventHandler(
    ITrainingSessionRepository sessionRepository,
    ITrainerCalendarRepository calendarRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<AccountErasedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawSessionsOfErasedAccount";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(AccountErasedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var sessions = await sessionRepository.GetByTrainerIdAsync(
            UserId.Create(integrationEvent.UserId), cancellationToken);

        await SessionWithdrawals.ApplyAsync(
            sessions,
            (session, calendar) => TrainingSessionPlanningDomainService.WithdrawTrainer(session, calendar, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken);
    }
}
