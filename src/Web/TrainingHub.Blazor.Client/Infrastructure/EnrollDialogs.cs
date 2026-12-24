using MudBlazor;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Opens the dialogs for joining and leaving a session.
/// </summary>
/// <remarks>
/// The enrollment dialog sends the enrollment itself, so a refusal is read where the member chose the seat
/// and they can choose another without starting over (ADR 0128). The departure dialog only asks for confirmation.
/// </remarks>
public static class EnrollDialogs
{
    /// <summary>
    /// Asks which seat and enrolls, and answers <see langword="true"/> once the API accepted it.
    /// </summary>
    /// <param name="dialogService">The dialog service the page injects.</param>
    /// <param name="session">The session the member chose.</param>
    /// <param name="title">The dialog's own title bar.</param>
    /// <param name="transferFrom">The current commitment when the member changes sessions.</param>
    /// <param name="heldPlaceRefused">
    /// Given when a make-up proposal holds the last place of the room for the member (ADR 0211), who may then choose
    /// it. Called when the room is refused all the same, because another date has no seat left.
    /// </param>
    /// <returns>Whether the member is now enrolled.</returns>
    public static async Task<bool> EnrollAsync(
        IDialogService dialogService, OfferedSessionHttpResponse session, string title, EnrollmentHttpResponse? transferFrom = null,
        Action? heldPlaceRefused = null)
    {
        ArgumentNullException.ThrowIfNull(dialogService);

        var parameters = new DialogParameters<EnrollDialog> { { dialog => dialog.Session, session } };
        if (transferFrom is not null)
        {
            parameters.Add(dialog => dialog.TransferFrom, transferFrom);
        }

        if (heldPlaceRefused is not null)
        {
            parameters.Add(dialog => dialog.HeldPlaceRefused, heldPlaceRefused);
        }

        var dialog = await dialogService.ShowAsync<EnrollDialog>(title, parameters, Options);
        return await ConfirmedAsync(dialog);
    }

    /// <summary>Shows the affected classes and asks whether to leave permanently.</summary>
    internal static async Task<bool> ConfirmDepartureAsync(
        IDialogService dialogService, string title, IReadOnlyList<EnrollmentOccurrenceHttpResponse> affectedDays)
    {
        var parameters = new DialogParameters<LeaveSessionDialog> { { dialog => dialog.AffectedDays, affectedDays } };
        var dialog = await dialogService.ShowAsync<LeaveSessionDialog>(title, parameters, Options);
        return await ConfirmedAsync(dialog);
    }

    /// <summary>Shows what declining one moved class changes, and asks whether to give that seat back.</summary>
    internal static async Task<bool> ConfirmDeclineAsync(
        IDialogService dialogService,
        string title,
        EnrollmentOccurrenceHttpResponse day,
        IReadOnlyList<EnrollmentOccurrenceHttpResponse> remaining,
        bool isFree)
    {
        var parameters = new DialogParameters<DeclineOccurrenceDialog>
        {
            { dialog => dialog.Day, day },
            { dialog => dialog.Remaining, remaining },
            { dialog => dialog.IsFree, isFree }
        };
        var dialog = await dialogService.ShowAsync<DeclineOccurrenceDialog>(title, parameters, Options);
        return await ConfirmedAsync(dialog);
    }

    /// <summary>Asks which classes to miss and which one to come back for, and answers the request to send.</summary>
    internal static async Task<RequestParticipationBreakHttpRequest?> AskForBreakAsync(
        IDialogService dialogService, string title, IReadOnlyList<EnrollmentOccurrenceHttpResponse> classes)
    {
        var parameters = new DialogParameters<RequestBreakDialog> { { dialog => dialog.Classes, classes } };
        var dialog = await dialogService.ShowAsync<RequestBreakDialog>(title, parameters, Options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: RequestParticipationBreakHttpRequest request } ? request : null;
    }

    /// <summary>Shows the classes an early return gives back, and asks whether to return.</summary>
    internal static async Task<bool> ConfirmReturnAsync(
        IDialogService dialogService, string title, IReadOnlyList<EnrollmentOccurrenceHttpResponse> givenBack)
    {
        var parameters = new DialogParameters<ReturnEarlyDialog> { { dialog => dialog.GivenBack, givenBack } };
        var dialog = await dialogService.ShowAsync<ReturnEarlyDialog>(title, parameters, Options);

        return await ConfirmedAsync(dialog);
    }

    /// <summary>
    /// Asks what would help the participant attend and for their consent, and sends it. A refusal
    /// stays in the dialog.
    /// </summary>
    internal static async Task<bool> RequestAccommodationsAsync(
        IDialogService dialogService, string title, IReadOnlyCollection<string> current, Func<IReadOnlyList<string>, Task> send)
    {
        var parameters = new DialogParameters<AccommodationsDialog>
        {
            { dialog => dialog.Current, current },
            { dialog => dialog.Send, send }
        };
        var dialog = await dialogService.ShowAsync<AccommodationsDialog>(title, parameters, Options);
        return await ConfirmedAsync(dialog);
    }

    private static DialogOptions Options { get; } = new()
    {
        CloseButton = true,
        CloseOnEscapeKey = true,
        MaxWidth = MaxWidth.Small,
        FullWidth = true
    };

    private static async Task<bool> ConfirmedAsync(IDialogReference dialog)
    {
        var result = await dialog.Result;

        return result is { Canceled: false, Data: true };
    }
}
