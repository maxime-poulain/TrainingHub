using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// One move of an occurrence, as it is kept: from when, to when, by whom, at what instant and in
/// which category.
/// </summary>
/// <remarks>
/// An entry of a history that only grows. The history itself is written by
/// <see cref="TrainingSession.RescheduleOccurrence"/> and by nothing else: a caller can build an
/// entry, and has no way of adding it to an occurrence.
/// </remarks>
public sealed class OccurrenceReschedule : ValueObject
{
    /// <summary>
    /// The schedule the occurrence had before the move.
    /// </summary>
    public OccurrenceSchedule PreviousSchedule { get; private init; }

    /// <summary>
    /// The schedule the occurrence was moved to.
    /// </summary>
    public OccurrenceSchedule NewSchedule { get; private init; }

    /// <summary>
    /// Whether the move was planned or forced by something unforeseen.
    /// </summary>
    public RescheduleReason Reason { get; private init; }

    /// <summary>
    /// The account that moved the occurrence.
    /// </summary>
    public UserId RescheduledBy { get; private init; }

    /// <summary>
    /// The instant the move was recorded, in UTC.
    /// </summary>
    public DateTimeOffset RescheduledAt { get; private init; }

    /// <summary>
    /// What was written about the move, or <see langword="null"/> when nothing was. Confidential.
    /// </summary>
    public RescheduleNote? Note { get; private init; }

    /// <summary>When the old appointment was called off, if announced before the new date was decided.</summary>
    public DateTimeOffset? PostponedAt { get; private init; }

    private OccurrenceReschedule(
        OccurrenceSchedule previousSchedule,
        OccurrenceSchedule newSchedule,
        RescheduleReason reason,
        UserId rescheduledBy,
        DateTimeOffset rescheduledAt,
        RescheduleNote? note,
        DateTimeOffset? postponedAt)
    {
        PreviousSchedule = previousSchedule;
        NewSchedule = newSchedule;
        Reason = reason;
        RescheduledBy = rescheduledBy;
        RescheduledAt = rescheduledAt;
        Note = note;
        PostponedAt = postponedAt;
    }

    /// <summary>
    /// Builds an <see cref="OccurrenceReschedule"/> from parts that are already valid.
    /// </summary>
    /// <param name="previousSchedule">The schedule the occurrence had.</param>
    /// <param name="newSchedule">The schedule it is moved to.</param>
    /// <param name="reason">Whether the move is planned or unforeseen.</param>
    /// <param name="rescheduledBy">The account recording the move.</param>
    /// <param name="rescheduledAt">The instant the move is recorded.</param>
    /// <param name="note">What was written about it, if anything.</param>
    /// <param name="postponedAt">The earlier postponement, which proves the former slot was never taught.</param>
    /// <returns>The value, or a refusal when the two schedules are the same: that is not a move.</returns>
    public static Result<OccurrenceReschedule> Create(
        OccurrenceSchedule previousSchedule,
        OccurrenceSchedule newSchedule,
        RescheduleReason reason,
        UserId rescheduledBy,
        DateTimeOffset rescheduledAt,
        RescheduleNote? note = null,
        DateTimeOffset? postponedAt = null)
    {
        ArgumentNullException.ThrowIfNull(previousSchedule);
        ArgumentNullException.ThrowIfNull(newSchedule);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(rescheduledBy);

        if (newSchedule == previousSchedule)
        {
            return Result<OccurrenceReschedule>.Failure(TrainingSessionErrorCodes.RescheduleMovesNothing,
                "A reschedule moves the occurrence to another schedule.");
        }

        return Result<OccurrenceReschedule>.Success(new OccurrenceReschedule(
            previousSchedule, newSchedule, reason, rescheduledBy, rescheduledAt.ToUniversalTime(), note, postponedAt?.ToUniversalTime()));
    }

    /// <summary>
    /// The slot in force at an instant, once the occurrence moved away from it: what a participant
    /// agreed to when they enrolled, and lost (ADR 0196).
    /// </summary>
    /// <param name="agreedAt">The instant asked about.</param>
    /// <param name="moves">The occurrence's reschedules, oldest first.</param>
    /// <param name="current">When the occurrence takes place now.</param>
    /// <returns>That former slot, or <see langword="null"/> while the occurrence is held then.</returns>
    public static OccurrenceSchedule? SlotLeftSince(
        DateTimeOffset agreedAt, IEnumerable<OccurrenceReschedule> moves, OccurrenceSchedule current)
    {
        ArgumentNullException.ThrowIfNull(moves);
        ArgumentNullException.ThrowIfNull(current);

        var agreed = moves.FirstOrDefault(move => move.RescheduledAt > agreedAt)?.PreviousSchedule;
        return agreed == current ? null : agreed;
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return PreviousSchedule;
        yield return NewSchedule;
        yield return Reason;
        yield return RescheduledBy;
        yield return RescheduledAt;
        yield return Note;
        yield return PostponedAt;
    }
}
