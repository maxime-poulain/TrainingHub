using System.Globalization;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>The examples of the contract that the screens and the API share (issue #482).</summary>
internal static class FeedbackRightSamples
{
    /// <summary>The end of Ana's suspension: May 30, 2027 at 12:00 in Brussels.</summary>
    public static readonly DateTimeOffset SuspensionEnd = Utc("2027-05-30T10:00:00Z");

    /// <summary>A member without a warning.</summary>
    public static FeedbackRightHttpResponse Open() => new() { CanAnswer = true, ActiveWarnings = [] };

    /// <summary>A member with one active warning, who may still answer.</summary>
    public static FeedbackRightHttpResponse Warned() => new()
    {
        CanAnswer = true,
        ActiveWarnings = [Warning("2027-02-01T10:00:00Z", "2027-05-02T10:00:00Z", "Discriminatory")]
    };

    /// <summary>Ana on April 15: suspended, with two of her three warnings left.</summary>
    public static FeedbackRightHttpResponse Suspended() => new()
    {
        CanAnswer = false,
        SuspendedUntil = SuspensionEnd,
        ActiveWarnings =
        [
            Warning("2027-02-01T10:00:00Z", "2027-05-02T10:00:00Z", "Insulting"),
            Warning("2027-03-01T10:00:00Z", "2027-05-30T10:00:00Z", "Insulting")
        ]
    };

    /// <summary>An instant as the API writes it.</summary>
    /// <param name="instant">The instant in UTC.</param>
    public static DateTimeOffset Utc(string instant) => DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);

    private static ActiveWarningHttpResponse Warning(string decidedAt, string endsAt, string ground) => new()
    {
        DecidedAt = Utc(decidedAt),
        EndsAt = Utc(endsAt),
        Ground = ground
    };
}
