using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// What every change Scheduling makes to many sessions at once, with no request behind it, does
/// once it knows which sessions it concerns: decide in each, beside its trainer's calendar, and
/// commit the lot.
/// </summary>
/// <remarks>
/// <para>
/// Two callers: the reactions to another context's facts (ADR 0118), and the settlement of the
/// enrollments that have closed (ADR 0121). The decision is the domain's, through
/// <see cref="TrainingSessionPlanningDomainService"/>; this only loads, stages and commits, the way
/// a use case would. A discarded draft is removed, every other session is updated whether it
/// changed or not: marking its root checks its version, so a seat reserved after the read fails the
/// commit instead of being overruled by a decision taken without it, and the caller tries again —
/// the outbox at its next attempt, the settlement at its next poll.
/// </para>
/// <para>
/// A trainer with no stored calendar is committed to nothing, so an empty one stands in for it
/// and is not written.
/// </para>
/// </remarks>
internal static class SessionDecisions
{
    /// <summary>
    /// Decides in each session, frees what its trainer no longer delivers, and commits.
    /// </summary>
    /// <param name="sessions">The sessions concerned.</param>
    /// <param name="decide">The domain's decision, asked of one session and its trainer's calendar.</param>
    /// <param name="sessionRepository">The sessions' repository.</param>
    /// <param name="calendarRepository">The calendars' repository.</param>
    /// <param name="unitOfWork">The unit of work the reaction commits through.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <param name="withdrawal">The trainer whose temporary assignments also need review.</param>
    /// <param name="beforeCommit">Stages facts about the decisions in this same transaction.</param>
    internal static async Task ApplyAsync(
        IReadOnlyCollection<TrainingSession> sessions,
        Func<TrainingSession, TrainerCalendar, Result> decide,
        ITrainingSessionRepository sessionRepository,
        ITrainerCalendarRepository calendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        CancellationToken cancellationToken,
        (TrainerId Trainer, TrainerWithdrawal Kind, DateTimeOffset At)? withdrawal = null,
        Func<CancellationToken, Task>? beforeCommit = null)
    {
        var sessionsByTrainer = sessions.ToLookup(session => session.TrainerId);
        var trainers = sessionsByTrainer.Select(group => group.Key).ToHashSet();
        IReadOnlyList<TrainingSession> duties = [];
        if (withdrawal is { } departure)
        {
            trainers.Add(departure.Trainer);
            duties = await sessionRepository.GetReplacementDutiesAsync(departure.Trainer, departure.At, cancellationToken);
        }

        var staged = false;
        foreach (var trainer in trainers)
        {
            var storedCalendar = await calendarRepository.GetByTrainerIdAsync(trainer, cancellationToken);
            var calendar = storedCalendar ?? TrainerCalendar.OpenFor(trainer);

            foreach (var session in sessionsByTrainer[trainer])
            {
                decide(session, calendar).Switch(
                    () => Stage(session, sessionRepository),
                    errors => throw new InvalidOperationException(
                        $"A session refused a decision the domain never refuses: {string.Join(", ", errors.Select(error => error.ErrorCode))}."));
            }

            if (withdrawal is { } removal && trainer == removal.Trainer)
            {
                staged = WithdrawAssignments(removal.Kind, removal.At, calendar, duties, sessionRepository);
            }

            if (storedCalendar is not null && (sessionsByTrainer.Contains(trainer) || (trainer == withdrawal?.Trainer && staged)))
            {
                calendarRepository.Update(storedCalendar);
            }
        }

        if (sessions.Count > 0 || staged)
        {
            if (beforeCommit is not null)
            {
                await beforeCommit(cancellationToken);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Withdraws a training that may come back from every session of it, and stages the fact that
    /// reassures the participants of each published session this delivery first keeps for them.
    /// </summary>
    /// <remarks>
    /// Its trainer unpublished the training or the administration withheld it: either may be undone,
    /// and the sessions answer both the same way (ADR 0118). A replay sees the committed flag, so
    /// only the transition this delivery causes is announced, and a session an earlier withdrawal
    /// had already kept is not announced again (NOT-12). The fact names the session and nothing
    /// else: why the training left the catalog is not Scheduling's to tell (ADR 0187).
    /// </remarks>
    /// <param name="sessions">Every session of the training.</param>
    /// <param name="now">The instant of the delivery.</param>
    /// <param name="sessionRepository">The sessions' repository.</param>
    /// <param name="calendarRepository">The calendars' repository.</param>
    /// <param name="unitOfWork">The unit of work the reaction commits through.</param>
    /// <param name="publisher">Stages the fact in the transaction that keeps the session.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    internal static Task WithdrawTrainingReversiblyAsync(
        IReadOnlyCollection<TrainingSession> sessions,
        DateTimeOffset now,
        ITrainingSessionRepository sessionRepository,
        ITrainerCalendarRepository calendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher,
        CancellationToken cancellationToken)
    {
        var candidates = sessions.Where(session => !session.KeptForItsParticipants).ToList();

        return ApplyAsync(
            sessions,
            (session, calendar) => TrainingSessionPlanningDomainService.WithdrawTraining(
                session, calendar, TrainingWithdrawal.Reversible, now),
            sessionRepository,
            calendarRepository,
            unitOfWork,
            cancellationToken,
            beforeCommit: async token =>
            {
                foreach (var session in candidates.Where(candidate => candidate.KeptForItsParticipants))
                {
                    await publisher.PublishAsync(new TrainingSessionMaintainedIntegrationEvent(session.Id.Value), token);
                }
            });
    }

    private static bool WithdrawAssignments(TrainerWithdrawal kind, DateTimeOffset now, TrainerCalendar calendar,
        IReadOnlyList<TrainingSession> duties, ITrainingSessionRepository sessionRepository)
    {
        foreach (var session in duties)
        {
            TrainingSessionPlanningDomainService.WithdrawSubstitute(session, calendar, now).Switch(
                () => sessionRepository.Update(session),
                _ => throw new InvalidOperationException("The substitute's assignment could not be withdrawn."));
        }

        if (kind != TrainerWithdrawal.Final || calendar.Unavailabilities.Count == 0)
        {
            return duties.Count > 0;
        }

        return calendar.EraseUnavailabilities().Match(
            () => true,
            _ => throw new InvalidOperationException("A calendar refused to erase a deleted trainer's declarations."));
    }

    private static void Stage(TrainingSession session, ITrainingSessionRepository sessionRepository)
    {
        if (session.Status == TrainingSessionStatus.Discarded)
        {
            sessionRepository.Delete(session);
        }
        else
        {
            sessionRepository.Update(session);
        }
    }
}
