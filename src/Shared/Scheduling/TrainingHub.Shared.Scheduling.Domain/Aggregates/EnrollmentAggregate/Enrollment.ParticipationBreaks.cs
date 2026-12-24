using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

// The breaks a participant takes from a session they stay enrolled in (ADR 0199). Every change
// arrives through EnrollmentDomainService, which reads the session's occurrences first.
public sealed partial class Enrollment
{
    private readonly List<ParticipationBreak> _participationBreaks = [];

    /// <summary>
    /// Every break the participant asked for, oldest first. The seats stay theirs throughout: a
    /// break changes who is expected, never who holds a seat (ADR 0199).
    /// </summary>
    public IReadOnlyCollection<ParticipationBreak> ParticipationBreaks => _participationBreaks.AsReadOnly();

    /// <summary>Whether the participant misses an occurrence by agreement, while keeping its seat.</summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>Whether an approved break covers it.</returns>
    internal bool IsOnBreakFor(TrainingOccurrenceId trainingOccurrenceId)
        => _participationBreaks.Exists(taken => taken.Covers(trainingOccurrenceId));

    /// <summary>
    /// Refuses a change of seat for an occurrence of an approved break: the seat waits as it was, and
    /// may change once the participant is back.
    /// </summary>
    internal Result EnsureItIsAttended(TrainingOccurrenceId trainingOccurrenceId)
        => IsOnBreakFor(trainingOccurrenceId)
            ? Result.Failure(EnrollmentErrorCodes.OnBreak, "You are on break for this class. Return before changing your seat.")
            : Result.Success();

    /// <summary>Records a request, in place of one nobody answered in time.</summary>
    internal Result RequestBreak(ParticipationBreak requested, IReadOnlyCollection<TrainingOccurrenceId> yetToBegin)
    {
        if (_participationBreaks.Exists(taken => taken.StatusWith(yetToBegin).IsOpen))
        {
            return Result.Failure(EnrollmentErrorCodes.BreakAlreadyOpen,
                "You already have a break. Retract the request or return before asking for another.");
        }

        return CloseBreaks(requested.RequestedAt, yetToBegin).Tap(() =>
        {
            _participationBreaks.Add(requested);
            AddDomainEvent(new ParticipationBreakRequestedDomainEvent(Id, TrainingSessionId, Participant, requested));
        });
    }

    /// <summary>
    /// Records the trainer's answer. An absence reported for an occurrence of an approved break goes
    /// with it: nobody expects the participant there any longer.
    /// </summary>
    internal Result DecideBreak(ParticipationBreak pending, BreakDecision decision)
        => pending.With(decision).Match(
            decided =>
            {
                _participationBreaks[_participationBreaks.IndexOf(pending)] = decided;
                _absenceReports.RemoveAll(report => decided.Covers(report.TrainingOccurrenceId));
                AddDomainEvent(new ParticipationBreakDecidedDomainEvent(Id, TrainingSessionId, Participant, decided));
                return Result.Success();
            },
            Result.Failure);

    /// <summary>Takes back the request awaiting an answer. Taking it back twice changes nothing.</summary>
    internal Result RetractBreak(DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        if (_participationBreaks.LastOrDefault() is not { Decision: null } last)
        {
            return BreakChanged("This request no longer awaits an answer. Review your enrollment.");
        }

        return last.EndedAt.HasValue ? Result.Success() : CloseBreaks(now, []);
    }

    /// <summary>
    /// Brings the participant back for every occurrence of their break that has not begun. With none
    /// left, or once they are back, it changes nothing and announces nothing.
    /// </summary>
    internal Result ReturnFromBreak(DateTimeOffset now, IReadOnlyCollection<TrainingOccurrenceId> yetToBegin)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        var index = _participationBreaks.FindLastIndex(taken => taken.Decision?.Approved == true);
        if (index < 0)
        {
            return BreakChanged("You are not on break. Review your enrollment.");
        }

        if (_participationBreaks[index].StatusWith(yetToBegin) != ParticipationBreakStatus.Approved)
        {
            return Result.Success();
        }

        return _participationBreaks[index].EndAt(now, yetToBegin).Match(
            ended =>
            {
                _participationBreaks[index] = ended;
                AddDomainEvent(new ParticipantReturnedFromBreakDomainEvent(Id, TrainingSessionId, Participant, ended));
                return Result.Success();
            },
            Result.Failure);
    }

    /// <summary>
    /// Ends what is still open of a break when the enrollment ends or a new request replaces it,
    /// without announcing it: the end of the enrollment has its own notice. The occurrences already
    /// missed stay on break, and correcting an exclusion revives none of it.
    /// </summary>
    internal Result CloseBreaks(DateTimeOffset now, IReadOnlyCollection<TrainingOccurrenceId> yetToBegin)
    {
        var closedResult = Result.Success();
        for (var position = 0; position < _participationBreaks.Count; position++)
        {
            var taken = _participationBreaks[position];
            if (!taken.IsPending && taken.StatusWith(yetToBegin) != ParticipationBreakStatus.Approved)
            {
                continue;
            }

            var index = position;
            closedResult = closedResult.Bind(() => taken.EndAt(now, yetToBegin).Match(
                ended =>
                {
                    _participationBreaks[index] = ended;
                    return Result.Success();
                },
                Result.Failure));
        }

        return closedResult;
    }

    private static Result BreakChanged(ErrorSentence reason) => Result.Failure(EnrollmentErrorCodes.BreakChanged, reason);
}
