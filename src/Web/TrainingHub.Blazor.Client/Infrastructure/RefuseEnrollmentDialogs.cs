using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>Asks the trainer to confirm one irreversible refusal before sending it.</summary>
internal static class RefuseEnrollmentDialogs
{
    internal static async Task<RefuseEnrollmentHttpRequest?> AskAsync(
        IDialogService dialogs, string title, TrainingOccurrenceHttpResponse? firstDay)
    {
        var parameters = new DialogParameters<RefuseEnrollmentDialog> { { dialog => dialog.FirstDay, firstDay } };
        var options = new DialogOptions
        {
            CloseButton = true,
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };

        var dialog = await dialogs.ShowAsync<RefuseEnrollmentDialog>(title, parameters, options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: RefuseEnrollmentHttpRequest request } ? request : null;
    }
}
