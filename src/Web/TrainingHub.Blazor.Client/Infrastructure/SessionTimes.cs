using System.Globalization;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Writes a session's instants the way its participants live them: in Brussels time, in the page's
/// culture.
/// </summary>
/// <remarks>
/// A session is planned in Brussels time and kept as instants (ADR 0113, ADR 0117), so the instant
/// travels and the wall clock is the reader's to rebuild. The browser's own zone would be the wrong
/// one for a participant reading from abroad a session they attend in Brussels.
/// </remarks>
public static class SessionTimes
{
    private static readonly TimeZoneInfo Brussels = TimeZoneInfo.FindSystemTimeZoneById("Europe/Brussels");

    /// <summary>The day of an instant in Brussels, written in full: "Monday 15 March 2027".</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The day, in the current culture.</returns>
    public static string Day(DateTimeOffset instant) =>
        Day(LocalDay(instant));

    /// <summary>The time of day of an instant in Brussels: "09:00".</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The time, in the current culture.</returns>
    public static string Time(DateTimeOffset instant) =>
        InBrussels(instant).ToString("t", CultureInfo.CurrentCulture);

    /// <summary>
    /// The time of day of an exclusive deadline in Brussels. Its seconds are left out, so it never reads later
    /// than it is. In the hour that happens twice when the clocks go back, the offset says which one is meant.
    /// </summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The time, in the current culture.</returns>
    public static string DeadlineTime(DateTimeOffset instant) =>
        Brussels.IsAmbiguousTime(instant)
            ? $"{Time(instant)} {InBrussels(instant).ToString("zzz", CultureInfo.CurrentCulture)}"
            : Time(instant);

    /// <summary>
    /// The end of a period, moved to the next minute when it falls between two, so that nobody is refused at the time
    /// they read.
    /// </summary>
    /// <param name="end">The first instant after the period.</param>
    /// <returns>The same instant, or the first whole minute after it.</returns>
    public static DateTimeOffset WholeMinute(DateTimeOffset end)
    {
        var beyond = end.Ticks % TimeSpan.TicksPerMinute;
        return beyond == 0 ? end : end.AddTicks(TimeSpan.TicksPerMinute - beyond);
    }

    /// <summary>
    /// The minute at which a suspended member can answer a survey again, or nothing when the survey closes first.
    /// </summary>
    /// <param name="closesAt">The first instant at which the survey refuses an answer.</param>
    /// <param name="suspendedUntil">The first instant at which the member may answer again.</param>
    /// <returns>The minute to show, or <see langword="null"/>.</returns>
    public static DateTimeOffset? ReturnBefore(DateTimeOffset closesAt, DateTimeOffset suspendedUntil) =>
        WholeMinute(suspendedUntil) is var back && back < closesAt ? back : null;

    /// <summary>The weekday of an instant in Brussels, abbreviated: "Mon".</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The weekday, in the current culture.</returns>
    public static string Weekday(DateTimeOffset instant) => Weekday(LocalDay(instant));

    /// <summary>The day of the month of an instant in Brussels: "15".</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The day number.</returns>
    public static string DayOfMonth(DateTimeOffset instant) => DayOfMonth(LocalDay(instant));

    /// <summary>The month and year of an instant in Brussels, abbreviated: "Mar 2027".</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The month and year, in the current culture.</returns>
    public static string MonthAndYear(DateTimeOffset instant) => MonthAndYear(LocalDay(instant));

    // A proposed time has no offset until Scheduling accepts it. In particular a trainer
    // correcting a skipped hour must see the exact wall time they chose (ADR 0175).
    internal static string Day(DateTime day) => day.ToString("D", CultureInfo.CurrentCulture);

    internal static string Time(TimeSpan time) => TimeOnly.FromTimeSpan(time).ToString("t", CultureInfo.CurrentCulture);

    internal static string Weekday(DateTime day) => day.ToString("ddd", CultureInfo.CurrentCulture);

    internal static string DayOfMonth(DateTime day) => day.Day.ToString(CultureInfo.CurrentCulture);

    internal static string MonthAndYear(DateTime day) => day.ToString("MMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>
    /// The calendar day an instant falls on in Brussels, as a date picker holds one: the wall-clock
    /// date at midnight, with no zone.
    /// </summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The day.</returns>
    public static DateTime LocalDay(DateTimeOffset instant) => InBrussels(instant).Date;

    /// <summary>The time of day an instant falls on in Brussels, as a time picker holds one.</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The time of day.</returns>
    public static TimeSpan LocalTime(DateTimeOffset instant) => InBrussels(instant).TimeOfDay;

    /// <summary>
    /// A day a picker chose, as the API's date field carries one: midnight, offset zero, so the
    /// generated client writes the same calendar day back.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The value to send.</returns>
    public static DateTimeOffset AsApiDay(DateTime day) =>
        new(day.Year, day.Month, day.Day, 0, 0, 0, TimeSpan.Zero);

    /// <summary>An amount in euros, to the cent, in the current culture: "544.50" or "544,50".</summary>
    /// <param name="amount">The amount, as the API computed it.</param>
    /// <returns>The amount, without its currency sign.</returns>
    public static string Euros(double amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    /// <summary>Resolve an observed wall time, including midnight at the end of a class.</summary>
    internal static DateTimeOffset? Observation(DateTimeOffset start, TimeSpan? time)
    {
        if (time is null)
        {
            return null;
        }

        var local = LocalDay(start).Add(time.Value);
        if (time == TimeSpan.Zero && LocalTime(start) > TimeSpan.Zero)
        {
            local = local.AddDays(1);
        }

        if (Brussels.IsAmbiguousTime(local) || Brussels.IsInvalidTime(local))
        {
            throw new ArgumentException("Choose an unambiguous time in Brussels.", nameof(time));
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, Brussels);
    }

    private static DateTimeOffset InBrussels(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Brussels);
}
