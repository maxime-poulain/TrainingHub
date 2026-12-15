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
        InBrussels(instant).ToString("D", CultureInfo.CurrentCulture);

    /// <summary>The time of day of an instant in Brussels: "09:00".</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The time, in the current culture.</returns>
    public static string Time(DateTimeOffset instant) =>
        InBrussels(instant).ToString("t", CultureInfo.CurrentCulture);

    /// <summary>An amount in euros, to the cent, in the current culture: "544.50" or "544,50".</summary>
    /// <param name="amount">The amount, as the API computed it.</param>
    /// <returns>The amount, without its currency sign.</returns>
    public static string Euros(double amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private static DateTimeOffset InBrussels(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, Brussels);
}
