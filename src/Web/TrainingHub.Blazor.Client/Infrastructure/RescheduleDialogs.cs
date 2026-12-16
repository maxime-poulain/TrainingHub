using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Where a day moves to and why, as the trainer chose it, in Brussels time.
/// </summary>
/// <param name="Day">The calendar day it moves to.</param>
/// <param name="StartsAt">When it starts, on that day.</param>
/// <param name="EndsAt">When it ends, on that day.</param>
/// <param name="Reason">Whether the move is <c>Planned</c> or <c>Unforeseen</c>.</param>
/// <param name="Note">What the trainer wrote about it, or <see langword="null"/>.</param>
public sealed record RescheduleChoice(DateTime Day, TimeSpan StartsAt, TimeSpan EndsAt, string Reason, string? Note);

/// <summary>
/// Opens the dialog that reschedules a day somebody already enrolled for, and answers what the
/// trainer chose.
/// </summary>
public static class RescheduleDialogs
{
    /// <summary>
    /// Asks where a day moves to and why, starting from its current hours, and answers
    /// <see langword="null"/> when the trainer backs out.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <param name="current">The day and hours it holds now.</param>
    /// <returns>What the trainer chose, or <see langword="null"/>.</returns>
    public static async Task<RescheduleChoice?> AskAsync(IDialogService dialogService, string title, OccurrenceChoice current)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var parameters = new DialogParameters<RescheduleDialog> { { dialog => dialog.Current, current } };

        var options = new DialogOptions
        {
            CloseButton = true,
            // Stated rather than inherited, for the reason ReasonDialogs gives (ADR 0093).
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true
        };

        var dialog = await dialogService.ShowAsync<RescheduleDialog>(title, parameters, options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: RescheduleChoice choice } ? choice : null;
    }
}
