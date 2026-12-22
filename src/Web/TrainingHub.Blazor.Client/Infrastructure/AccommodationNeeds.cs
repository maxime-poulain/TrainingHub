using Microsoft.Extensions.Localization;
using TrainingHub.Translations;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// The practical needs the API publishes, in the order a participant chooses from.
/// </summary>
internal static class AccommodationNeeds
{
    internal static IReadOnlyList<string> All { get; } =
        ["StepFreeAccess", "AdaptedSeating", "CaptionsOrWrittenSupport", "LargePrint", "ExtraBreaks"];

    // A newer API may return a need this client cannot name yet.
    internal static string Label(string need, IStringLocalizer<EnrollmentResources> words) =>
        All.Contains(need) ? words[$"Need{need}"] : words["NeedUnknown"];

    internal static string Line(IEnumerable<string> needs, IStringLocalizer<EnrollmentResources> words) =>
        string.Join(", ", needs.Select(need => Label(need, words)));
}
