using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// An occurrence its session no longer holds, as it stood when it was called off (ADR 0194).
/// </summary>
/// <remarks>
/// A value rather than an entity: nothing about it changes again. It keeps the slot, the earlier
/// moves, the author and the instant, so the class that was called off is still known once the
/// session goes on without it.
/// </remarks>
public sealed class CanceledOccurrence : ValueObject
{
    /// <summary>The occurrence that was called off.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private init; }

    /// <summary>The slot it held, or the former slot of an occurrence that awaited a new date.</summary>
    public OccurrenceSchedule Schedule { get; private init; }

    /// <summary>Why, when and by whom it was called off. The note stays confidential.</summary>
    public SessionCancellation Cancellation { get; private init; }

    /// <summary>When it was postponed without a date, if it still awaited one.</summary>
    public DateTimeOffset? PostponedAt { get; private init; }

    /// <summary>The moves it went through before, oldest first.</summary>
    public IReadOnlyList<OccurrenceReschedule> Reschedules { get; private init; }

    /// <summary>The places it was moved to before, oldest first (ADR 0195).</summary>
    public IReadOnlyList<VenueChange> VenueChanges { get; private init; }

    private CanceledOccurrence(
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule schedule,
        SessionCancellation cancellation,
        DateTimeOffset? postponedAt,
        IReadOnlyList<OccurrenceReschedule> reschedules,
        IReadOnlyList<VenueChange> venueChanges)
    {
        TrainingOccurrenceId = trainingOccurrenceId;
        Schedule = schedule;
        Cancellation = cancellation;
        PostponedAt = postponedAt;
        Reschedules = reschedules;
        VenueChanges = venueChanges;
    }

    /// <summary>
    /// Records an occurrence as it stands when somebody calls it off.
    /// </summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="schedule">The slot it held.</param>
    /// <param name="cancellation">Why, when and by whom.</param>
    /// <param name="postponedAt">When it was postponed, if it awaited a new date.</param>
    /// <param name="reschedules">Its earlier moves, oldest first.</param>
    /// <param name="venueChanges">Its earlier changes of place, oldest first.</param>
    /// <returns>
    /// The record, or a refusal when nobody signed the cancellation: what the system decides ends the
    /// whole session.
    /// </returns>
    public static Result<CanceledOccurrence> Create(
        TrainingOccurrenceId trainingOccurrenceId,
        OccurrenceSchedule schedule,
        SessionCancellation cancellation,
        DateTimeOffset? postponedAt,
        IEnumerable<OccurrenceReschedule> reschedules,
        IEnumerable<VenueChange> venueChanges)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(cancellation);
        ArgumentNullException.ThrowIfNull(reschedules);
        ArgumentNullException.ThrowIfNull(venueChanges);

        return cancellation.CanceledBy is null
            ? Result<CanceledOccurrence>.Failure(TrainingSessionErrorCodes.UnknownCancellationCause,
                $"'{cancellation.Cause}' is a cause the system records for a whole session, not for one occurrence.")
            : Result<CanceledOccurrence>.Success(new CanceledOccurrence(
                trainingOccurrenceId, schedule, cancellation, postponedAt?.ToUniversalTime(), [.. reschedules], [.. venueChanges]));
    }

    /// <summary>
    /// Whether a participant was promised this occurrence: they had enrolled before it was called
    /// off. Whoever enrolls later agrees to the occurrences that remain.
    /// </summary>
    /// <param name="enrolledAt">When the participant enrolled.</param>
    /// <returns>Whether its share of the agreed price is owed to them.</returns>
    public bool WasPromisedTo(DateTimeOffset enrolledAt) => enrolledAt <= Cancellation.CanceledAt;

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return TrainingOccurrenceId;
        yield return Schedule;
        yield return Cancellation;
        yield return PostponedAt;
        foreach (var reschedule in Reschedules)
        {
            yield return reschedule;
        }

        foreach (var change in VenueChanges)
        {
            yield return change;
        }
    }
}
