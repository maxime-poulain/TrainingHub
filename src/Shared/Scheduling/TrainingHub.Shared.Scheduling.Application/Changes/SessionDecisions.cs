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
    /// <param name="deletedTrainer">Whose private declarations to erase, even without sessions.</param>
    /// <param name="beforeCommit">Stages facts about the decisions in this same transaction.</param>
    internal static async Task ApplyAsync(
        IReadOnlyCollection<TrainingSession> sessions,
        Func<TrainingSession, TrainerCalendar, Result> decide,
        ITrainingSessionRepository sessionRepository,
        ITrainerCalendarRepository calendarRepository,
        ISchedulingUnitOfWork unitOfWork,
        CancellationToken cancellationToken,
        TrainerId? deletedTrainer = null,
        Func<CancellationToken, Task>? beforeCommit = null)
    {
        var sessionsByTrainer = sessions.ToLookup(session => session.TrainerId);
        var trainers = sessionsByTrainer.Select(group => group.Key).ToHashSet();
        if (deletedTrainer is not null)
        {
            trainers.Add(deletedTrainer);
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

            var hasDeclarations = trainer == deletedTrainer && calendar.Unavailabilities.Count > 0;
            if (hasDeclarations)
            {
                calendar.EraseUnavailabilities().Switch(
                    () => calendarRepository.Update(calendar),
                    _ => throw new InvalidOperationException("A calendar refused to erase a deleted trainer's declarations."));
                staged = true;
            }
            else if (storedCalendar is not null && sessionsByTrainer.Contains(trainer))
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
