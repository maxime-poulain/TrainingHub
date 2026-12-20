using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

public static partial class TrainingSessionPlanningDomainService
{
    /// <summary>Check the entire selection without reserving any time until the colleague agrees.</summary>
    public static Result ProposeReplacement(TrainingSession session, TrainerCalendar candidate,
        UserId requestedBy, IReadOnlyCollection<TrainingOccurrenceId> selection, DateTimeOffset now, OccurrenceSchedule? schedule = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(requestedBy);
        ArgumentNullException.ThrowIfNull(selection);

        return session.ProposeReplacement(candidate.Id, requestedBy, selection, now, schedule,
            selected => CheckSelection(session, candidate, selected, now, false, schedule));
    }

    /// <summary>Settle an invitation and move the commitments only when the entire selection still fits.</summary>
    public static Result AnswerReplacement(TrainingSession session, TrainerCalendar candidate,
        TrainerReplacementId proposalId, bool accept, bool eligible,
        IReadOnlyDictionary<TrainerId, TrainerCalendar> previous, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(previous);

        return session.AnswerReplacement(proposalId, candidate.Id, accept, now, selected =>
        {
            if (!eligible || selected.Any(item => !previous.ContainsKey(item.ReplacementTrainerId ?? session.TrainerId)))
            {
                return Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "The colleague cannot take this assignment.");
            }

            var schedule = session.Replacements.Single(item => item.Id == proposalId).ProposedSchedule;
            return CheckSelection(session, candidate, selected, now, true, schedule).Bind(() =>
            {
                var result = Result.Success();
                foreach (var item in selected)
                {
                    result = result.Bind(() => previous[item.ReplacementTrainerId ?? session.TrainerId].Release(item.Id));
                }

                return result;
            });
        });
    }

    private static Result CheckSelection(TrainingSession session, TrainerCalendar calendar,
        IReadOnlyCollection<TrainingOccurrence> selected, DateTimeOffset now, bool commit, OccurrenceSchedule? schedule)
    {
        var pending = new List<CalendarCommitment>();
        var result = Result.Success();
        foreach (var item in selected)
        {
            result = result.Bind(() => calendar.CheckReservation(session.Id, item.Id, schedule ?? item.Schedule,
                session.Delivery?.Location?.Address, pending));
        }

        return result.Bind(() => commit
            ? calendar.ReserveAll(pending, now)
            : CalendarAvailability.CheckJourneys(calendar.Commitments.Select(item => (item.Schedule, item.Address, false))
                .Concat(pending.Select(item => (item.Schedule, item.Address, true))).OrderBy(item => item.Schedule.StartsAt), now));
    }

    /// <summary>Cancellation frees all commitments held by a substitute.</summary>
    public static Result ReleaseReplacement(TrainingSession session, TrainerCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(calendar);

        return session.Cancellation is null
            ? Result.Failure(TrainingSessionErrorCodes.InvalidReplacement, "The session is still scheduled.")
            : calendar.ReleaseSession(session.Id);
    }
}
