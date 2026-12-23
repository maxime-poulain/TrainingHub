using Microsoft.AspNetCore.Components;
using MudBlazor;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// The words of a make-up class the API publishes, and the dialogs that ask for, confirm and propose one (ADR 0200).
/// </summary>
/// <remarks>
/// Each dialog sends its own request, so a refusal is read where the choice can still change. When the
/// make-up itself moved on, the dialog has the page behind it read again and offers nothing but to close.
/// That page is told through an <see cref="EventCallback"/>: a plain delegate would read it without drawing it.
/// </remarks>
internal static class MakeUps
{
    // Compared ordinally: protocol values.
    internal const string Requested = "Requested";
    internal const string Proposed = "Proposed";
    internal const string Booked = "Booked";
    internal const string Refused = "Refused";
    internal const string Canceled = "Canceled";
    internal const string Missed = "Missed";
    internal const string Closed = "Closed";

    internal const string Onsite = "Onsite";
    internal const string Remote = "Remote";
    internal const string Hybrid = "Hybrid";

    private static DialogOptions Options { get; } = new()
    {
        CloseButton = true,
        CloseOnEscapeKey = true,
        MaxWidth = MaxWidth.Small,
        FullWidth = true
    };

    /// <summary>Whether the refusal says that what the dialog shows is no longer there to answer.</summary>
    internal static bool IsStale(ApiException refusal) => refusal.StatusCode is 404 or 409;

    /// <summary>Whether a class of the session has begun, so that an absence may have been recorded.</summary>
    internal static bool MayHaveMissedAClass(EnrollmentHttpResponse enrollment, DateTimeOffset now) =>
        enrollment is { Status: "Confirmed", Session: { } session }
        && session.Occurrences.Any(day => day is { Postponed: false, OnBreak: false, DeclinedAt: null } && day.StartsAt <= now);

    /// <summary>Asks which class the participant would like, or none, and sends the request.</summary>
    internal static Task<bool> RequestAsync(
        IDialogService dialogs, string title, Guid enrollmentId, Guid missedOccurrenceId, EventCallback changed) =>
        ShowAsync<RequestMakeUpDialog>(dialogs, title, new()
        {
            { dialog => dialog.EnrollmentId, enrollmentId },
            { dialog => dialog.MissedOccurrenceId, missedOccurrenceId },
            { dialog => dialog.Changed, changed }
        });

    /// <summary>Shows the class proposed, asks for the seat and keeps the place held for it.</summary>
    internal static Task<bool> ConfirmAsync(
        IDialogService dialogs, string title, MakeUpHttpResponse makeUp, EventCallback changed) =>
        ShowAsync<ConfirmMakeUpDialog>(dialogs, title, new()
        {
            { dialog => dialog.MakeUp, makeUp },
            { dialog => dialog.Changed, changed }
        });

    /// <summary>Asks which of the trainer's classes is equivalent, and proposes it.</summary>
    internal static Task<bool> ProposeAsync(
        IDialogService dialogs, string title, MakeUpRequestHttpResponse request, EventCallback changed) =>
        ShowAsync<ProposeMakeUpDialog>(dialogs, title, new()
        {
            { dialog => dialog.Request, request },
            { dialog => dialog.Changed, changed }
        });

    private static async Task<bool> ShowAsync<TDialog>(
        IDialogService dialogs, string title, DialogParameters<TDialog> parameters)
        where TDialog : ComponentBase
    {
        var dialog = await dialogs.ShowAsync<TDialog>(title, parameters, Options);
        var result = await dialog.Result;

        return result is { Canceled: false, Data: true };
    }
}
