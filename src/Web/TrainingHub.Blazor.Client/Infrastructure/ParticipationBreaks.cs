using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// What the screens work out from the dates of a participation break before asking the API, which
/// decides (ADR 0199). Not the coffee breaks of one class, which its attendance sheet times.
/// </summary>
internal static class ParticipationBreaks
{
    // The words the API publishes, compared ordinally: protocol values.
    internal const string Requested = "Requested";
    internal const string Lapsed = "Lapsed";
    internal const string Refused = "Refused";
    internal const string Approved = "Approved";
    internal const string Ended = "Ended";

    /// <summary>The refusal of a break one of whose classes has begun.</summary>
    internal const string ClassStarted = "TrainingSession.OccurrenceStarted";

    /// <summary>The dated classes the participant holds, earliest first.</summary>
    internal static IReadOnlyList<EnrollmentOccurrenceHttpResponse> DatedClassesOf(EnrollmentHttpResponse enrollment) =>
    [
        .. (enrollment.Session?.Occurrences ?? [])
            .Where(day => day is { DeclinedAt: null, Postponed: false })
            .OrderBy(day => day.StartsAt)
    ];

    /// <summary>The classes a break may begin with. The clock only hides one that started while the page stayed open.</summary>
    internal static IReadOnlyList<EnrollmentOccurrenceHttpResponse> FirstMissedAmong(
        IReadOnlyList<EnrollmentOccurrenceHttpResponse> classes, DateTimeOffset now) =>
        [.. classes.Where(day => day.CanTakeBreak && day.StartsAt > now)];

    /// <summary>The classes to come back for: any later one, as far as every class before it can be missed.</summary>
    internal static IReadOnlyList<EnrollmentOccurrenceHttpResponse> ReturnsAfter(
        IReadOnlyList<EnrollmentOccurrenceHttpResponse> classes, Guid firstMissed)
    {
        EnrollmentOccurrenceHttpResponse[] onward = [.. classes.SkipWhile(day => day.Id != firstMissed)];

        return
        [
            .. onward.Skip(1)
                .Take(onward.TakeWhile(day => day.CanTakeBreak).Count())
                .Where(day => day.InterruptedStart is null)
        ];
    }

    /// <summary>Every class from the first one missed until the return, which the request names one by one.</summary>
    internal static IReadOnlyList<EnrollmentOccurrenceHttpResponse> MissedBetween(
        IReadOnlyList<EnrollmentOccurrenceHttpResponse> classes, Guid firstMissed, Guid returnClass) =>
        [.. classes.SkipWhile(day => day.Id != firstMissed).TakeWhile(day => day.Id != returnClass)];

    /// <summary>The classes an early return gives back: those of the approved break yet to begin.</summary>
    internal static IReadOnlyList<EnrollmentOccurrenceHttpResponse> GivenBackTo(EnrollmentHttpResponse enrollment, DateTimeOffset now)
    {
        var named = (enrollment.ParticipationBreak?.Occurrences ?? []).Select(missed => missed.TrainingOccurrenceId).ToHashSet();

        return
        [
            .. (enrollment.Session?.Occurrences ?? [])
                .Where(day => day is { OnBreak: true, InterruptedStart: null } && named.Contains(day.Id)
                    && (day.Postponed || day.StartsAt > now))
                .OrderBy(day => day.StartsAt)
        ];
    }

    /// <summary>Whether a class of the request no longer starts when it did, so that nobody can approve it.</summary>
    internal static bool DatesChanged(ParticipationBreakHttpResponse requested, IReadOnlyDictionary<Guid, DateTimeOffset> starts) =>
        requested.Occurrences.Append(requested.ReturnOccurrence)
            .Any(named => !starts.TryGetValue(named.TrainingOccurrenceId, out var start) || start != named.StartsAt);
}
