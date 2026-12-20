using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>Reviews a particular participant and session before sending the exclusion.</summary>
internal static class ExcludeEnrollmentDialogs
{
    internal static async Task<ExcludeEnrollmentHttpRequest?> AskAsync(
        IDialogService dialogs, string title, DisciplineCaseHttpResponse current, string? trainingTitle)
    {
        var parameters = new DialogParameters<ExcludeEnrollmentDialog>
        {
            { dialog => dialog.Case, current },
            { dialog => dialog.Title, trainingTitle }
        };
        var options = new DialogOptions
        {
            CloseButton = true,
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };

        var dialog = await dialogs.ShowAsync<ExcludeEnrollmentDialog>(title, parameters, options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: ExcludeEnrollmentHttpRequest request } ? request : null;
    }
}
