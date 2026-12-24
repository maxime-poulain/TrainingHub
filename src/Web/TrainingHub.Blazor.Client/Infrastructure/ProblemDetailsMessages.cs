using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Reads the sentences a problem document carries, whichever envelope it arrived in.
/// </summary>
/// <remarks>
/// This API publishes two: a model-binding refusal is <c>ValidationProblemDetails</c> — the
/// per-field messages under <c>errors</c>, no <c>detail</c> — while a business refusal carries
/// <c>domainErrors</c>, the list of <c>errorCode</c>/<c>errorMessage</c> pairs the domain raised,
/// of which <c>detail</c> repeats only the first (ADR 0004, ADR 0012). NSwag models neither, so
/// both arrive in the extension data as <see cref="JsonElement"/>. Written once because every page
/// reads a refusal the same way: the sentences are what a person can act on ("Email 'x' is
/// already taken."), and the title above them is what remains when the document carries none.
/// </remarks>
public static partial class ProblemDetailsMessages
{
    /// <summary>
    /// The messages of a problem document — per field, per domain error, or the one sentence the
    /// document leads with — or the fallback when it carries none of them.
    /// </summary>
    /// <param name="problem">The problem document the API answered.</param>
    /// <param name="fallback">What to say when the document names nothing better itself.</param>
    public static IEnumerable<string> Read(ProblemDetails problem, string fallback) =>
        ReadByItem(problem, fallback).Select(error => error.Message);

    // A page branches on the stable code of a refusal, never on its translated sentence.
    internal static bool Names(ProblemDetails problem, string errorCode) =>
        problem.AdditionalProperties.TryGetValue("domainErrors", out var extension)
        && extension is JsonElement { ValueKind: JsonValueKind.Array } errors
        && errors.EnumerateArray().Any(error => Carries(error, errorCode));

    private static bool Carries(JsonElement error, string errorCode) =>
        error.ValueKind == JsonValueKind.Object
        && error.TryGetProperty("errorCode", out var code)
        && code.ValueKind == JsonValueKind.String
        && code.ValueEquals(errorCode);

    // The API names the hours of the other class as an interval in UTC. A person reads them like every other
    // date of the screen: in Brussels time and in their language (USR-17). Anything else stays as it was written.
    private static string InBrusselsTime(string sentence) => UtcInterval().Replace(sentence, interval =>
        DateTimeOffset.TryParse(interval.Groups["start"].Value, CultureInfo.InvariantCulture, out var start)
        && DateTimeOffset.TryParse(interval.Groups["end"].Value, CultureInfo.InvariantCulture, out var end)
            ? $" — {SessionTimes.Day(start)}, {SessionTimes.Time(start)} – {SessionTimes.Time(end)}"
            : interval.Value);

    [GeneratedRegex(@" \(UTC\) — (?<start>[0-9T:-]+Z)/(?<end>[0-9T:-]+Z)", RegexOptions.CultureInvariant)]
    private static partial Regex UtcInterval();

    // Batch operations keep the request order so an indexed refusal can stay beside its input.
    // A session-wide error is still shown even when a particular date was also refused.
    internal static IEnumerable<(int? ItemIndex, string Message)> ReadByItem(ProblemDetails problem, string fallback)
    {
        ArgumentNullException.ThrowIfNull(problem);

        if (problem.AdditionalProperties.TryGetValue("errors", out var raw)
            && raw is JsonElement { ValueKind: JsonValueKind.Object } fields)
        {
            var messages = fields
                .EnumerateObject()
                .SelectMany(field => field.Value.EnumerateArray())
                .Select(message => message.GetString())
                .Where(message => !string.IsNullOrWhiteSpace(message))
                .Select(message => ((int?)null, message!))
                .ToList();

            if (messages.Count > 0)
            {
                return messages;
            }
        }

        if (problem.AdditionalProperties.TryGetValue("domainErrors", out var extension)
            && extension is JsonElement { ValueKind: JsonValueKind.Array } domainErrors)
        {
            var messages = new List<(int?, string)>();
            foreach (var error in domainErrors.EnumerateArray())
            {
                if (error.ValueKind != JsonValueKind.Object
                    || !error.TryGetProperty("errorMessage", out var message)
                    || message.ValueKind != JsonValueKind.String
                    || string.IsNullOrWhiteSpace(message.GetString()))
                {
                    continue;
                }

                var index = error.TryGetProperty("itemIndex", out var item)
                    && item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var value)
                        ? value
                        : (int?)null;
                var sentence = message.GetString()!;
                messages.Add((index, Carries(error, "TrainingSession.CommitmentConflict") ? InBrusselsTime(sentence) : sentence));
            }

            if (messages.Count > 0)
            {
                return messages;
            }
        }

        return [(null, problem.Detail ?? problem.Title ?? fallback)];
    }
}
