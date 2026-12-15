using Microsoft.Extensions.Localization;
using MudBlazor;
using TrainingHub.GeneratedClients;
using TrainingHub.Translations;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Sends one change of a session and tells the trainer what became of it, the same way for every
/// change the session screens make.
/// </summary>
/// <remarks>
/// A session is edited on the version the page read, and the API answers 412 when another request
/// changed it first (ADR 0010). The screen does not merge: it says so and reads the session again,
/// which is also how it learns the next version, because a change answers the session without the
/// header that carries it.
/// </remarks>
public static class SessionChanges
{
    private const int StatusNotFound = 404;
    private const int StatusPreconditionFailed = 412;

    /// <summary>
    /// Runs a change, and answers whether the API accepted it.
    /// </summary>
    /// <param name="change">The call to make.</param>
    /// <param name="snackbar">Where the outcome is told.</param>
    /// <param name="words">The session surface's words.</param>
    /// <param name="accepted">What to tell the trainer when the change is accepted.</param>
    /// <returns><see langword="true"/> when the change was accepted.</returns>
    public static async Task<bool> TryAsync(
        Func<Task> change,
        ISnackbar snackbar,
        IStringLocalizer<SessionResources> words,
        string accepted)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(snackbar);
        ArgumentNullException.ThrowIfNull(words);

        try
        {
            await change();
            snackbar.Add(accepted, Severity.Success);
            return true;
        }
        catch (ApiException<ProblemDetails> exception) when (exception.StatusCode == StatusPreconditionFailed)
        {
            snackbar.Add(words["ChangedElsewhere"], Severity.Warning);
        }
        catch (ApiException<ProblemDetails> exception) when (exception.StatusCode == StatusNotFound)
        {
            snackbar.Add(words["SessionNotFound"], Severity.Error);
        }
        catch (ApiException<ProblemDetails> exception)
        {
            // The session's own refusal, one sentence per rule it applied, translated per code
            // (ADR 0089).
            foreach (var message in ProblemDetailsMessages.Read(exception.Result, words["ChangeRefused"]))
            {
                snackbar.Add(message, Severity.Error);
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            snackbar.Add(words["ChangeFailed"], Severity.Error);
        }

        return false;
    }
}
