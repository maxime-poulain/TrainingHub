using Microsoft.AspNetCore.Components.Authorization;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// One read of the caller's own document, shared per scope, answering two questions: the standing
/// the banners render, and the portrait address the user menu shows.
/// </summary>
/// <remarks>
/// For a trainer both answers come from the same <c>GET /Trainer/me</c>, so a second interface on
/// the same class is what keeps the layout from asking the API twice for one document. A member
/// who is nobody's trainer has no standing and no portrait, but has an address to prove: their
/// verification is read from <c>GET /Auth/me</c> instead, so the banner asks them too (ADR 0126).
/// <para>
/// It also decides, once, whether that read is worth making at all. An account that is nobody's
/// trainer has no standing and no portrait on this surface, and the API says so with a <c>403</c>
/// — so an administrator used to spend one refused call per scope to be told what their own
/// identity already said. Asking the identity first is what makes the refusal unnecessary rather
/// than merely handled, and it belongs here rather than at the five call sites: the banner, the
/// user menu and three pages all ask this class, and a guard repeated five times is four chances
/// to forget it (ADR 0078).
/// </para>
/// <para>
/// What is shared is one caller's document, so it lasts exactly as long as that caller does.
/// Signing in and out happen inside the running application — no page is reloaded — and this
/// source lives as long as the application: without the subscription below, the trainer who signs
/// in after somebody else signed out is answered the previous one's standing, reason included.
/// </para>
/// </remarks>
public sealed class TrainerStandingSource
    : ITrainerStandingSource, ITrainerPortraitSource, IDisposable
{
    private const string Suspended = "Suspended";

    private readonly ITrainerClient _trainerClient;
    private readonly IAuthClient _authClient;
    private readonly AuthenticationStateProvider _authenticationStateProvider;

    private Task<Document>? _document;

    /// <summary>
    /// Builds the source, and has it told whenever the caller changes.
    /// </summary>
    /// <param name="trainerClient">The API's own account of the caller's profile.</param>
    /// <param name="authClient">The API's own account of the caller's account, for a member.</param>
    /// <param name="authenticationStateProvider">Who the caller is, and when that changes.</param>
    public TrainerStandingSource(
        ITrainerClient trainerClient,
        IAuthClient authClient,
        AuthenticationStateProvider authenticationStateProvider)
    {
        _trainerClient = trainerClient;
        _authClient = authClient;
        _authenticationStateProvider = authenticationStateProvider;

        _authenticationStateProvider.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public Task<TrainerStanding> GetAsync() => StandingAsync(_document ??= ReadAsync());

    /// <inheritdoc />
    public async Task<TrainerStanding> RefreshAsync()
    {
        _document = ReadAsync();

        var standing = await StandingAsync(_document);
        Changed?.Invoke();

        return standing;
    }

    /// <inheritdoc />
    public async Task<string?> FindOwnPortraitAsync()
    {
        var trainer = (await (_document ??= ReadAsync())).Trainer;

        // The authenticated route, addressed by identifier with the photo's identity as a cache
        // buster — the same address the profile page builds (ADR 0063). No photo, or no trainer
        // behind the account, both answer nothing rather than a placeholder.
        return trainer is { PhotoId: not null }
            ? $"api/Trainer/{trainer.Id}/photo?v={trainer.PhotoId}"
            : null;
    }

    private static async Task<TrainerStanding> StandingAsync(Task<Document> read)
    {
        var (trainer, account) = await read;

        if (trainer is not null)
        {
            return new TrainerStanding(
                IsSuspended: string.Equals(trainer.Status, Suspended, StringComparison.Ordinal),
                Reason: trainer.SuspensionReason,
                IsEmailVerified: trainer.IsEmailVerified);
        }

        // A member has no standing to lose, only an address to prove. Nothing read at all fails
        // open on both flags: a failed read must neither accuse somebody of a sanction nor nag
        // somebody who already clicked their link (ADR 0057, ADR 0090).
        return account is null
            ? TrainerStanding.Active
            : TrainerStanding.Active with { IsEmailVerified = account.EmailVerified };
    }

    private async Task<Document> ReadAsync()
    {
        var caller = (await _authenticationStateProvider.GetAuthenticationStateAsync()).User;

        try
        {
            if (caller.HasClaim(claim => claim.Type == SessionClaims.TrainerId))
            {
                return new Document((await _trainerClient.GetCurrentAsync()).Result, null);
            }

            if (caller.Identity?.IsAuthenticated == true && !caller.IsInRole(SessionRoles.Administrator))
            {
                return new Document(null, await _authClient.GetCurrentAccountAsync());
            }

            // A visitor, or an administrator. Neither document is theirs to have, and the API
            // would say so: the same question, asked where it costs nothing instead of where it
            // costs a round trip and a refusal.
            return Document.None;
        }
        catch (Exception exception)
        {
            // The read failed, and a banner raised by a failed read would accuse somebody of a
            // sanction they may not be under. The generator's own sentence goes to the console,
            // never on screen. The caller's identity is checked above, so a 403 here means the
            // cookie and the token have drifted apart — which is a failure, not an administrator.
            // Wider than ApiException on purpose: an unreachable BFF surfaces here as
            // HttpRequestException, and every caller of this source is a page initializer that a
            // throw would kill outright.
            Console.Error.WriteLine(exception);

            return Document.None;
        }
    }

    /// <summary>
    /// Forgets the document read for the previous caller, and says so.
    /// </summary>
    /// <remarks>
    /// Nothing is read here: the next question asks the new identity first, exactly as the first
    /// one did, so a visitor who has just signed out costs no call at all. The banners listen to
    /// <see cref="Changed"/> and ask again, which is what takes one trainer's sanction off the
    /// next one's screen.
    /// </remarks>
    private void OnAuthenticationStateChanged(Task<AuthenticationState> state)
    {
        _document = null;
        Changed?.Invoke();
    }

    /// <inheritdoc />
    public void Dispose() =>
        _authenticationStateProvider.AuthenticationStateChanged -= OnAuthenticationStateChanged;

    // What was read for the caller: a trainer's profile, a member's account, or neither.
    private sealed record Document(TrainerHttpResponse? Trainer, AccountHttpResponse? Account)
    {
        public static readonly Document None = new(null, null);
    }
}
