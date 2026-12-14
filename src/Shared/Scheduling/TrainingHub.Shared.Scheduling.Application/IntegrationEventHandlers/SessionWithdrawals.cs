using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// What every reaction of Scheduling to another context's fact does once it knows which sessions
/// the fact concerns: answer it in each, beside its trainer's calendar, and commit the lot.
/// </summary>
/// <remarks>
/// <para>
/// The decision is the domain's, through <see cref="TrainingSessionPlanningDomainService"/>; this
/// only loads, stages and commits, the way a use case would. A discarded draft is removed, every
/// other session is updated whether it changed or not: marking its root checks its version, so a
/// seat reserved after the read fails the commit instead of being overruled by a decision taken
/// without it, and the outbox tries the fact again (ADR 0118).
/// </para>
/// <para>
/// A trainer with no stored calendar is committed to nothing, so an empty one stands in for it
/// and is not written.
/// </para>
/// </remarks>
internal static class SessionWithdrawals
{
    /// <summary>
    /// Answers the fact in each session, frees what its trainer no longer delivers, and commits.
    /// </summary>
    /// <param name="sessions">The sessions the fact concerns.</param>
    /// <param name="withdraw">The domain's answer, asked of one session and its trainer's calendar.</param>
    /// <param name="sessionRepository">The sessions' repository.</param>
    /// <param name="calendarRepository">The calendars' repository.</param>
    /// <param name="unitOfWork">The unit of work the reaction commits through.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    internal static async Task ApplyAsync(
        IReadOnlyCollection<TrainingSession> sessions,
        Func<TrainingSession, TrainerCalendar, Result> withdraw,
        ITrainingSessionRepository sessionRepository,
        ITrainerCalendarRepository calendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        CancellationToken cancellationToken)
    {
        if (sessions.Count == 0)
        {
            return;
        }

        foreach (var sessionsOfOneTrainer in sessions.GroupBy(session => session.TrainerId))
        {
            var storedCalendar = await calendarRepository.GetByTrainerIdAsync(sessionsOfOneTrainer.Key, cancellationToken);
            var calendar = storedCalendar ?? TrainerCalendar.OpenFor(sessionsOfOneTrainer.Key);

            foreach (var session in sessionsOfOneTrainer)
            {
                withdraw(session, calendar).Switch(
                    () => Stage(session, sessionRepository),
                    errors => throw new InvalidOperationException(
                        $"A session refused to answer a withdrawal, which the domain never does: {string.Join(", ", errors.Select(error => error.ErrorCode))}."));
            }

            if (storedCalendar is not null)
            {
                calendarRepository.Update(storedCalendar);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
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
