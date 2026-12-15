using MudBlazor;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Opens the enrollment dialog for a session and answers whether the member ended up enrolled.
/// </summary>
/// <remarks>
/// The dialog sends the enrollment itself, so a refusal is read where the member chose the seat
/// and they can choose another without starting over (ADR 0128).
/// </remarks>
public static class EnrollDialogs
{
    /// <summary>
    /// Asks which seat and enrolls, and answers <see langword="true"/> once the API accepted it.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="session">The session the member chose.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <returns>Whether the member is now enrolled.</returns>
    public static async Task<bool> EnrollAsync(IDialogService dialogService, OfferedSessionHttpResponse session, string title)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var parameters = new DialogParameters<EnrollDialog> { { dialog => dialog.Session, session } };

        var options = new DialogOptions
        {
            CloseButton = true,
            // Stated rather than inherited, for the reason ReasonDialogs gives (ADR 0093).
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };

        var dialog = await dialogService.ShowAsync<EnrollDialog>(title, parameters, options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: true };
    }
}
