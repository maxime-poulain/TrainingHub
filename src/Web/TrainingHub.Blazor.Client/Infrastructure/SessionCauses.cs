using Microsoft.Extensions.Localization;
using TrainingHub.Translations;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// The words a trainer reads for why a session was canceled, and for why a day moved.
/// </summary>
/// <remarks>
/// The API answers the cause and the reason by their names, which are values rather than words
/// (ADR 0088); this is where the trainer's surface turns them into its own sentences. A name the
/// screen does not know yet reads as "another reason" rather than as a raw value.
/// </remarks>
public static class SessionCauses
{
    /// <summary>The words for a cancellation's cause.</summary>
    /// <param name="cause">The cause, as the API names it.</param>
    /// <param name="words">The session surface's localizer.</param>
    /// <returns>The cause in the reader's language.</returns>
    public static string Name(string? cause, IStringLocalizer<SessionResources> words)
    {
        ArgumentNullException.ThrowIfNull(words);

        return cause switch
        {
            "TrainerUnavailable" => words["CauseTrainerUnavailable"],
            "VenueUnavailable" => words["CauseVenueUnavailable"],
            "InsufficientDemand" => words["CauseInsufficientDemand"],
            "TrainingWithdrawn" => words["CauseTrainingWithdrawn"],
            "TrainerWithdrawn" => words["CauseTrainerWithdrawn"],
            "BelowMinimum" => words["CauseBelowMinimum"],
            _ => words["CauseOther"]
        };
    }

    /// <summary>The words for a reschedule, its reason and when it was recorded.</summary>
    /// <param name="reason">The reason, as the API names it.</param>
    /// <param name="recordedOn">The day the move was recorded, already written out.</param>
    /// <param name="words">The session surface's localizer.</param>
    /// <returns>The sentence in the reader's language.</returns>
    public static string Reschedule(string? reason, string recordedOn, IStringLocalizer<SessionResources> words)
    {
        ArgumentNullException.ThrowIfNull(words);

        return reason == "Unforeseen"
            ? words["RescheduledUnforeseen", recordedOn]
            : words["RescheduledPlanned", recordedOn];
    }
}
