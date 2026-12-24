using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

public sealed partial class TrainingSession
{
    private readonly List<CanceledOccurrence> _canceledOccurrences = [];

    /// <summary>
    /// The occurrences called off one by one, in the order they were. They are no longer among
    /// <see cref="Occurrences"/>, so nothing that counts, plans or settles an occurrence meets them
    /// (ADR 0194).
    /// </summary>
    public IReadOnlyCollection<CanceledOccurrence> CanceledOccurrences => _canceledOccurrences.AsReadOnly();

    /// <summary>
    /// Calls off one occurrence that has not begun, and goes on with the others.
    /// </summary>
    /// <remarks>
    /// Reached through <see cref="TrainingSessionPlanningDomainService.CancelOccurrence"/>, which
    /// frees the trainer who was to teach it. A session with nothing else taught or to be taught is
    /// canceled whole instead, so that its enrollments end with it (ENR-28).
    /// </remarks>
    /// <param name="id">The occurrence.</param>
    /// <param name="cancellation">Why, when and by whom.</param>
    /// <param name="notGiven">The occurrences recorded as not given, which teach nobody anything.</param>
    /// <param name="release">Frees the trainer who was to teach it.</param>
    /// <returns>
    /// Success, or a refusal: the session is not published, it has no such occurrence, the
    /// occurrence has begun, or no other occurrence was given or is still to come.
    /// </returns>
    internal Result CancelOccurrence(
        TrainingOccurrenceId id,
        SessionCancellation cancellation,
        IReadOnlyCollection<TrainingOccurrenceId> notGiven,
        Func<Result> release)
    {
        var publishedResult = EnsurePublished();
        var occurrence = _occurrences.Find(item => item.Id == id);
        if (occurrence is null)
        {
            return publishedResult.Bind(UnknownOccurrence);
        }

        return CanceledOccurrence.Create(id, occurrence.Schedule, cancellation, occurrence.PostponedAt,
                occurrence.Reschedules, occurrence.VenueChanges)
            .Match(canceled => publishedResult.Bind(() => CallOff(occurrence, canceled, notGiven, release)), Result.Failure);
    }

    private Result CallOff(
        TrainingOccurrence occurrence,
        CanceledOccurrence canceled,
        IReadOnlyCollection<TrainingOccurrenceId> notGiven,
        Func<Result> release)
    {
        var now = canceled.Cancellation.CanceledAt;
        return EnsureItNeverBegan(occurrence, now)
            .Bind(() => _occurrences.Exists(other => other != occurrence && !notGiven.Contains(other.Id))
                ? Result.Success()
                : Result.Failure(TrainingSessionErrorCodes.LastOccurrence,
                    "No other occurrence is given or still to come: cancel the whole session instead."))
            .Bind(release)
            .Tap(() =>
            {
                // One fact tells the colleague that the class is off and that the question about it is gone (NOT-55).
                var question = EndTheReturnOf(occurrence.Id, now);

                // An invitation is announced by its slot, so it ends while the occurrence still has one.
                EndInvitationsFor(occurrence.Id, now);
                var first = FirstSchedule;
                _occurrences.Remove(occurrence);
                _canceledOccurrences.Add(canceled);
                RenewIfFirstScheduleChanged(first);
                AddDomainEvent(new TrainingOccurrenceCanceledDomainEvent(Id, TrainingId, occurrence.Id, TrainerId,
                    occurrence.ReplacementTrainerId ?? TrainerId, canceled.Cancellation.Cause, occurrence.Schedule, question));

                // The fullest occurrence may be the one that left, which frees places on the others.
                AdvanceWaitingList(now);
            });
    }

    // The former slot of an occurrence that awaits a new date was never taught, however long ago it
    // was. An occurrence interrupted while under way was, and its evidence stays with it.
    private static Result EnsureItNeverBegan(TrainingOccurrence occurrence, DateTimeOffset now)
        => occurrence.InterruptedStart is not null || (!occurrence.AwaitsNewDate && occurrence.FirstStart <= now)
            ? OccurrenceBegun()
            : Result.Success();
}
