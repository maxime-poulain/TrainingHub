using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// A day and its hours as the trainer chose them, in Brussels time.
/// </summary>
/// <param name="Day">The calendar day.</param>
/// <param name="StartsAt">When it starts, on that day.</param>
/// <param name="EndsAt">When it ends, with 00:00 denoting the following midnight.</param>
public sealed record OccurrenceChoice(DateTime Day, TimeSpan StartsAt, TimeSpan EndsAt);

/// <summary>
/// Opens the dialog that asks for a day and its hours, and answers what the trainer chose.
/// </summary>
public static class OccurrenceDialogs
{
    /// <summary>
    /// Asks for a day and its hours, starting from what is given, and answers <see langword="null"/>
    /// when the trainer backs out.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <param name="verb">The confirming button's label.</param>
    /// <param name="initial">The day and hours to start from, or none.</param>
    /// <returns>What the trainer chose, or <see langword="null"/>.</returns>
    public static async Task<OccurrenceChoice?> AskAsync(
        IDialogService dialogService,
        string title,
        string verb,
        OccurrenceChoice? initial)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var parameters = new DialogParameters<OccurrenceDialog>
        {
            { dialog => dialog.Verb, verb },
            { dialog => dialog.Initial, initial }
        };

        var options = new DialogOptions
        {
            CloseButton = true,
            // Stated rather than inherited, for the reason ReasonDialogs gives (ADR 0093).
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true
        };

        var dialog = await dialogService.ShowAsync<OccurrenceDialog>(title, parameters, options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: OccurrenceChoice choice } ? choice : null;
    }
}
