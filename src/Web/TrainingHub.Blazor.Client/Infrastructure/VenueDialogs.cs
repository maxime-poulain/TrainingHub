using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Where an organizer moves one class, and why.
/// </summary>
/// <param name="Place">The place.</param>
/// <param name="Capacity">The seats of its room.</param>
/// <param name="Reason">Why, for the organizers alone.</param>
public sealed record VenueChoice(TrainingSessionPlaceHttpRequest Place, int Capacity, string Reason);

/// <summary>
/// How the dialog that moves a class ended.
/// </summary>
public enum VenueChangeOutcome
{
    /// <summary>The organizer changed nothing.</summary>
    Kept,

    /// <summary>The class moved.</summary>
    Moved,

    /// <summary>The class was no longer the one shown.</summary>
    ChangedElsewhere
}

/// <summary>
/// Opens the dialog that holds one class in another place.
/// </summary>
public static class VenueDialogs
{
    /// <summary>
    /// Asks where the class moves and why, and sends it. A refusal stays in the dialog.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <param name="slot">The class.</param>
    /// <param name="send">Sends the move for whoever asks.</param>
    /// <returns>How it ended.</returns>
    public static async Task<VenueChangeOutcome> ChangeAsync(
        IDialogService dialogService, string title, ReplacementSlotHttpResponse slot, Func<VenueChoice, Task> send)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var options = new DialogOptions
        {
            CloseButton = true,
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };

        var parameters = new DialogParameters<ChangeVenueDialog>
        {
            { dialog => dialog.Slot, slot },
            { dialog => dialog.Send, send }
        };
        var dialog = await dialogService.ShowAsync<ChangeVenueDialog>(title, parameters, options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: VenueChangeOutcome outcome } ? outcome : VenueChangeOutcome.Kept;
    }
}
