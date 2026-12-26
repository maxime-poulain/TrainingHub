using MudBlazor;
using TrainingHub.Blazor.Client.Components;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Opens the reason dialog and answers what the administrator wrote, or nothing.
/// </summary>
/// <remarks>
/// Both sanctions, and the search for the author of a removed comment, ask the same question in the same shape, so the plumbing between a page and
/// <see cref="ReasonDialog"/> — the parameter bag, the options, unwrapping the result — is written
/// once. What differs between them is only the words, and those are arguments.
/// </remarks>
public static class ReasonDialogs
{
    /// <summary>
    /// Asks for a reason, and answers <see langword="null"/> when the administrator backs out.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <param name="prompt">The verb before the subject — "Suspend", "Withhold".</param>
    /// <param name="subject">What is being acted on: a trainer's name, a training's title.</param>
    /// <param name="consequence">What this does and what it does not.</param>
    /// <param name="verb">The confirming button's label.</param>
    /// <param name="helper">Who reads the reason, when it is not the trainer.</param>
    public static async Task<string?> AskAsync(
        IDialogService dialogService,
        string title,
        string prompt,
        string subject,
        string consequence,
        string verb,
        string? helper = null)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var parameters = new DialogParameters<ReasonDialog>
        {
            { dialog => dialog.Prompt, prompt },
            { dialog => dialog.Subject, subject },
            { dialog => dialog.Consequence, consequence },
            { dialog => dialog.Verb, verb },
            { dialog => dialog.Helper, helper }
        };

        var options = new DialogOptions
        {
            CloseButton = true,
            // Stated rather than inherited: the provider's own is nullable and unset, so a
            // dialog that says nothing answers Escape however the library decided this
            // release. No test here can press that key (ADR 0093).
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };

        var dialog = await dialogService.ShowAsync<ReasonDialog>(title, parameters, options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: string reason } ? reason : null;
    }
}
