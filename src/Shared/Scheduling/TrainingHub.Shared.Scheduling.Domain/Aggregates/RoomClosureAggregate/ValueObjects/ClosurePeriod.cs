using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;

/// <summary>
/// The whole days during which a room is closed, in Brussels time.
/// </summary>
/// <remarks>
/// Written as a first and a last day, both closed, and kept as the two instants that bound them, so a
/// class is compared with a closure as it is with another class.
/// </remarks>
public sealed class ClosurePeriod : ValueObject
{
    /// <summary>The instant the first day begins, in UTC.</summary>
    public DateTimeOffset StartsAt { get; private init; }

    /// <summary>The instant the last day ends, in UTC, that instant excluded.</summary>
    public DateTimeOffset EndsAt { get; private init; }

    /// <summary>The first closed day, in Brussels.</summary>
    public DateOnly FirstDay => BrusselsTime.DayOf(StartsAt);

    /// <summary>The last closed day, in Brussels.</summary>
    public DateOnly LastDay => BrusselsTime.DayOf(EndsAt.AddTicks(-1));

    private ClosurePeriod(DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        StartsAt = startsAt;
        EndsAt = endsAt;
    }

    /// <summary>Bounds a closure by the days written for it.</summary>
    /// <param name="firstDay">The first closed day, in Brussels.</param>
    /// <param name="lastDay">The last closed day, in Brussels.</param>
    /// <returns>The period, or a refusal when the last day comes first.</returns>
    public static Result<ClosurePeriod> Create(DateOnly firstDay, DateOnly lastDay)
    {
        if (lastDay < firstDay || lastDay == DateOnly.MaxValue)
        {
            return Invalid();
        }

        var errors = new ErrorCollection();
        var start = BrusselsTime.Resolve(firstDay, TimeOnly.MinValue, errors);
        var end = BrusselsTime.Resolve(lastDay.AddDays(1), TimeOnly.MinValue, errors);

        return errors.Match(
            () => Result<ClosurePeriod>.Success(new ClosurePeriod(start.ToUniversalTime(), end.ToUniversalTime())),
            _ => Invalid());
    }

    /// <summary>Refuses a selection of dates as soon as one of them falls in a closure of its room.</summary>
    /// <param name="requested">The dates to book.</param>
    /// <param name="closed">The closures in force for the room.</param>
    /// <returns>Success, or the refusal of the whole selection.</returns>
    public static Result CheckOpen(IEnumerable<OccurrenceSchedule> requested, IReadOnlyList<ClosurePeriod> closed)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(closed);

        return requested.Any(slot => closed.Any(period => period.Includes(slot)))
            ? Result.Failure(RoomClosureErrorCodes.RoomClosed,
                "The room is closed for at least one of these times. Choose another room or another time.")
            : Result.Success();
    }

    /// <summary>Whether any part of a class falls in the closure.</summary>
    /// <param name="slot">When the class takes place.</param>
    /// <returns><see langword="true"/> when the two share more than an instant.</returns>
    public bool Includes(OccurrenceSchedule slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        return slot.StartsAt < EndsAt && StartsAt < slot.EndsAt;
    }

    private static Result<ClosurePeriod> Invalid() => Result<ClosurePeriod>.Failure(
        RoomClosureErrorCodes.InvalidPeriod, "The last closed day must be the first one or a later day.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return StartsAt;
        yield return EndsAt;
    }
}
