using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Why the trainer calls a session off, as they chose it.
/// </summary>
/// <param name="Cause">One of the causes a trainer may give.</param>
/// <param name="Note">What the trainer wrote beside it, or <see langword="null"/>.</param>
public sealed record SessionCancellationChoice(string Cause, string? Note);

/// <summary>
/// Opens the dialog that cancels a published session, and answers what the trainer chose.
/// </summary>
public static class CancelSessionDialogs
{
    /// <summary>
    /// Asks why the session is called off, and answers <see langword="null"/> when the trainer
    /// keeps it.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <returns>What the trainer chose, or <see langword="null"/>.</returns>
    public static async Task<SessionCancellationChoice?> AskAsync(IDialogService dialogService, string title)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var options = new DialogOptions
        {
            CloseButton = true,
            // Stated rather than inherited, for the reason ReasonDialogs gives (ADR 0093).
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true
        };

        var dialog = await dialogService.ShowAsync<CancelSessionDialog>(title, [], options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: SessionCancellationChoice choice } ? choice : null;
    }
}
