using Microsoft.AspNetCore.Components;
using MudBlazor;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>Lets a reader report one comment, and answers whether they did.</summary>
public static class ReportCommentDialogs
{
    /// <summary>Opens the dialog, and answers <see langword="true"/> once the report is sent.</summary>
    /// <param name="dialogs">The dialog service the page injects.</param>
    /// <param name="title">The dialog's own title.</param>
    /// <param name="comment">The comment to report.</param>
    /// <param name="outdated">Called when the comment left the page or changed since it was read.</param>
    public static async Task<bool> AskAsync(
        IDialogService dialogs, string title, PublicCommentHttpResponse comment, EventCallback outdated)
    {
        ArgumentNullException.ThrowIfNull(dialogs);

        var parameters = new DialogParameters<ReportCommentDialog>
        {
            { dialog => dialog.Comment, comment },
            { dialog => dialog.Outdated, outdated }
        };
        var options = new DialogOptions
        {
            CloseButton = true,
            CloseOnEscapeKey = true,
            MaxWidth = MaxWidth.Small,
            FullWidth = true
        };

        var dialog = await dialogs.ShowAsync<ReportCommentDialog>(title, parameters, options);

        return await dialog.Result is { Canceled: false };
    }
}
