using MudBlazor;
using TrainingHub.Blazor.Client.Components;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Asks a question before an action, and answers what the person chose.
/// </summary>
/// <remarks>
/// Every confirmation of the site is asked here, so each one opens on the answer that changes
/// nothing and closes the same way (ADR 0216).
/// </remarks>
public static class ConfirmationDialogs
{
    /// <summary>
    /// Asks, and answers <see langword="true"/> for yes, <see langword="false"/> for no and
    /// <see langword="null"/> when the person backs out, by the button, Escape or a click outside.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="title">The question, localized by whoever asks it.</param>
    /// <param name="message">What the action does.</param>
    /// <param name="yesText">The answer that carries the action out.</param>
    /// <param name="cancelText">The answer that changes nothing. Every question has one.</param>
    /// <param name="noText">The other way to carry the action out, for a question with three answers.</param>
    public static async Task<bool?> AskAsync(
        IDialogService dialogService, string title, string message, string yesText, string cancelText, string? noText = null)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var parameters = new DialogParameters<ConfirmationDialog>
        {
            { dialog => dialog.Message, message },
            { dialog => dialog.YesText, yesText },
            { dialog => dialog.CancelText, cancelText },
            { dialog => dialog.NoText, noText }
        };
        var options = new DialogOptions { CloseOnEscapeKey = true, BackdropClick = true };
        var dialog = await dialogService.ShowAsync<ConfirmationDialog>(title, parameters, options);

        return await dialog.Result is { Canceled: false, Data: bool answer } ? answer : null;
    }
}
