using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// When an occurrence takes place: the instant it starts and the instant it ends.
/// </summary>
/// <remarks>
/// <para>
/// Two instants rather than a day and two times of day: an instant means the same thing wherever
/// it is read, and comparing two of them never needs a time zone. Both are kept in UTC, so two
/// schedules built from the same moment written with different offsets are the same schedule.
/// </para>
/// <para>
/// People, however, write a schedule in the time of the place, and every place of this product is
/// in Belgium. <see cref="CreateInBrusselsTime"/> takes that wall-clock time, and
/// <see cref="BrusselsTime"/> turns it into an instant, refusing rather than guessing on the two
/// days a year on which it cannot — the hour that does not exist in spring, the hour that happens
/// twice in autumn.
/// </para>
/// </remarks>
public sealed class OccurrenceSchedule : ValueObject
{
    /// <summary>
    /// The instant the occurrence starts, in UTC.
    /// </summary>
    public DateTimeOffset StartsAt { get; private init; }

    /// <summary>
    /// The instant the occurrence ends, in UTC.
    /// </summary>
    public DateTimeOffset EndsAt { get; private init; }

    /// <summary>
    /// How long the occurrence lasts.
    /// </summary>
    public TimeSpan Duration => EndsAt - StartsAt;

    private OccurrenceSchedule(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        StartsAt = startsAt;
        EndsAt = endsAt;
    }

    /// <summary>
    /// Builds an <see cref="OccurrenceSchedule"/> from two instants.
    /// </summary>
    /// <param name="startsAt">The instant the occurrence starts.</param>
    /// <param name="endsAt">The instant the occurrence ends.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<OccurrenceSchedule> Create(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        if (endsAt <= startsAt)
        {
            return Result<OccurrenceSchedule>.Failure(TrainingSessionErrorCodes.OccurrenceEndsBeforeItStarts,
                "An occurrence ends after it starts.");
        }

        return Result<OccurrenceSchedule>.Success(
            new OccurrenceSchedule(startsAt.ToUniversalTime(), endsAt.ToUniversalTime()));
    }

    /// <summary>
    /// Builds an <see cref="OccurrenceSchedule"/> from a day and two times of day, read as the
    /// time in Brussels.
    /// </summary>
    /// <remarks>
    /// Only an end at midnight after a later start belongs to the following local date.
    /// </remarks>
    /// <param name="day">The day of the occurrence.</param>
    /// <param name="startsAt">The time of day it starts, in Brussels.</param>
    /// <param name="endsAt">The time of day it ends, in Brussels.</param>
    /// <returns>The value, or every rule it broke.</returns>
    public static Result<OccurrenceSchedule> CreateInBrusselsTime(DateOnly day, TimeOnly startsAt, TimeOnly endsAt)
    {
        var errors = new ErrorCollection();

        var start = BrusselsTime.Resolve(day, startsAt, errors);
        var endsAtMidnight = endsAt == TimeOnly.MinValue && startsAt > endsAt;
        if (endsAtMidnight && day == DateOnly.MaxValue)
        {
            errors.Add(TrainingSessionErrorCodes.OccurrenceEndsBeforeItStarts,
                "The next midnight is outside the calendar.");
            return Result<OccurrenceSchedule>.Failure(errors);
        }

        var end = BrusselsTime.Resolve(endsAtMidnight ? day.AddDays(1) : day, endsAt, errors);

        return errors.Match(() => Create(start, end), Result<OccurrenceSchedule>.Failure);
    }

    /// <summary>
    /// Whether this schedule and another share any stretch of time.
    /// </summary>
    /// <remarks>
    /// Two schedules that merely touch — one ending at the instant the other starts — do not
    /// overlap: a morning and an afternoon can follow each other without a gap.
    /// </remarks>
    /// <param name="other">The schedule to compare against.</param>
    /// <returns><see langword="true"/> when the two share more than an instant.</returns>
    public bool Overlaps(OccurrenceSchedule other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return StartsAt < other.EndsAt && other.StartsAt < EndsAt;
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return StartsAt;
        yield return EndsAt;
    }
}
