using System.Text.Json;
using Microsoft.Extensions.Localization;
using MudBlazor;
using TrainingHub.GeneratedClients;
using TrainingHub.Translations;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>Ask privately about the current trips and retry only with the reference the member accepted.</summary>
public static class TravelConfirmation
{
    /// <summary>Returns false when the member backed out without changing any seat.</summary>
    public static async Task<bool> RunAsync(
        IDialogService dialogs, IStringLocalizer<EnrollmentResources> text, Func<string?, Task> send)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(send);

        string? acknowledgment = null;
        while (true)
        {
            try
            {
                await send(acknowledgment);
                return true;
            }
            catch (ApiException<ProblemDetails> exception) when (
                exception.Result.AdditionalProperties.TryGetValue("domainErrors", out var raw)
                && raw is JsonElement { ValueKind: JsonValueKind.Array } errors
                && errors.GetArrayLength() == 1
                && errors[0].GetProperty("errorCode").GetString() == "TrainingSession.TravelWarning"
                && errors[0].GetProperty("acknowledgment").GetString() is { Length: > 0 } reference
                && reference != acknowledgment
                && errors[0].GetProperty("errorMessage").GetString() is { Length: > 0 } message)
            {
                if (await ConfirmationDialogs.AskAsync(dialogs, text["TravelTitle"], message,
                    yesText: text["TravelAccept"], cancelText: text["TravelCancel"]) != true)
                {
                    return false;
                }

                acknowledgment = reference;
            }
        }
    }
}
