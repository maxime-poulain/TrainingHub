using Microsoft.Extensions.Localization;
using TrainingHub.GeneratedClients;
using TrainingHub.Translations;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>The words a make-up class takes on every screen that names one.</summary>
internal static class MakeUpWords
{
    /// <summary>How a class is followed, with the city when somebody may go there.</summary>
    internal static string? Place(IStringLocalizer<MakeUpResources> text, string? mode, string? city) => mode switch
    {
        MakeUps.Remote => text["ModeRemote"],
        MakeUps.Onsite or MakeUps.Hybrid when city is not null => text["ClassChoice", text[$"Mode{mode}"], city],
        MakeUps.Onsite or MakeUps.Hybrid => text[$"Mode{mode}"],
        _ => city
    };

    /// <summary>A class on one line, for a choice.</summary>
    internal static string Line(IStringLocalizer<MakeUpResources> text, MakeUpClassHttpResponse candidate) =>
        candidate.EndsAt is { } end
            ? text["ClassLine", SessionTimes.Day(candidate.StartsAt), SessionTimes.Time(candidate.StartsAt), SessionTimes.Time(end)]
            : text["ClassStart", SessionTimes.Day(candidate.StartsAt), SessionTimes.Time(candidate.StartsAt)];
}
