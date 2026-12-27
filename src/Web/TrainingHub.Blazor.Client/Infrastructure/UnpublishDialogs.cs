using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Trainings;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Asks a trainer to confirm that a published training goes back to a draft.
/// </summary>
/// <remarks>
/// The list of trainings and the form that edits one both ask, so the question, its options and the
/// way its answer is read are written once. Anything but a confirmation is a no (ADR 0226).
/// </remarks>
public static class UnpublishDialogs
{
    /// <summary>
    /// Asks, and answers whether the trainer confirmed.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <param name="trainingTitle">The training, as its trainer knows it.</param>
    /// <param name="savesChanges">Whether confirming also saves what the trainer typed in the form.</param>
    /// <returns><see langword="true"/> when the trainer confirmed.</returns>
    public static async Task<bool> AskAsync(
        IDialogService dialogService, string title, string trainingTitle, bool savesChanges)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var parameters = new DialogParameters<UnpublishTrainingDialog>
        {
            { dialog => dialog.TrainingTitle, trainingTitle },
            { dialog => dialog.SavesChanges, savesChanges }
        };

        var options = new DialogOptions
        {
            CloseButton = true,
            // Stated rather than inherited, for the reason ReasonDialogs gives (ADR 0093).
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true
        };

        var dialog = await dialogService.ShowAsync<UnpublishTrainingDialog>(title, parameters, options);

        return await dialog.Result is { Canceled: false };
    }
}
