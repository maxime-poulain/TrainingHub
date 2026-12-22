using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Where a wall-clock time in Brussels becomes an instant.
/// </summary>
/// <remarks>
/// Every place of this product is in Belgium, and people write a time the way it reads on the
/// clocks there: an occurrence on a day from nine to noon, enrollment closing on a day at six. The
/// two values that are written that way resolve here, once, so the two nights a year on which the
/// clocks cannot answer — the hour that does not exist in spring, the hour that happens twice in
/// autumn — are refused the same way wherever they are met, rather than guessed.
/// </remarks>
internal static class BrusselsTime
{
    private static readonly TimeZoneInfo Brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");

    internal static DateTimeOffset Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Brussels);

    internal static DateOnly DayOf(DateTimeOffset instant)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, Brussels).DateTime);

    /// <summary>
    /// The instant a day and a time of day name in Brussels.
    /// </summary>
    /// <param name="day">The day, in Brussels.</param>
    /// <param name="time">The time of day, in Brussels.</param>
    /// <param name="errors">Where a time the clocks skip or repeat on that day is reported.</param>
    /// <returns>The instant, or <see langword="default"/> once a refusal has been reported.</returns>
    public static DateTimeOffset Resolve(DateOnly day, TimeOnly time, ErrorCollection errors)
    {
        var local = day.ToDateTime(time);

        if (Brussels.IsInvalidTime(local))
        {
            errors.Add(TrainingSessionErrorCodes.LocalTimeDoesNotExist,
                $"{time:HH\\:mm} does not exist in Brussels on {day:yyyy-MM-dd}: the clocks move forward that night.");
            return default;
        }

        if (Brussels.IsAmbiguousTime(local))
        {
            errors.Add(TrainingSessionErrorCodes.LocalTimeIsAmbiguous,
                $"{time:HH\\:mm} happens twice in Brussels on {day:yyyy-MM-dd}: the clocks move back that night.");
            return default;
        }

        var offset = Brussels.GetUtcOffset(local);
        if (local.Ticks - offset.Ticks < DateTime.MinValue.Ticks || local.Ticks - offset.Ticks > DateTime.MaxValue.Ticks)
        {
            errors.Add(TrainingSessionErrorCodes.LocalTimeDoesNotExist, "This local time cannot be represented in UTC.");
            return default;
        }

        return new DateTimeOffset(local, offset);
    }
}
