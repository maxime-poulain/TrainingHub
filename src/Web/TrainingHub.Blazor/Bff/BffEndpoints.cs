using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.GeneratedClients;
using TrainingHub.Translations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace TrainingHub.Blazor.Bff;

/// <summary>
/// The endpoints the front end talks to directly. The rest of the API is forwarded, except the
/// account actions nobody decided to forward.
/// </summary>
/// <remarks>
/// Sign-in cannot be forwarded like the rest: the API answers <c>/Auth/login</c> with the token
/// itself, and handing that response back to the browser would undo the entire arrangement. So this
/// host calls the API, keeps the token, and returns nothing but a cookie.
/// <para>
/// Registration could be forwarded — its response carries no credential — and deliberately is not:
/// the proxy's anonymous family is exactly the catalog's controllers (ADR 0062), and widening that
/// family for one POST would be a bigger door than one explicit endpoint beside sign-in. The
/// account conversation belongs to this host either way.
/// </para>
/// <para>
/// The contact message is the reverse case: it <em>was</em> forwarded, and deliberately no longer
/// is (ADR 0083). Its endpoint stands at the very address the proxy used to serve, because the
/// message now pays a toll on the way through — a Turnstile token, judged here, where the secret
/// key lives and the visitor's connection ends — and a proxied twin of the path would be a way
/// around the toll booth.
/// </para>
/// </remarks>
public static class BffEndpoints
{
    /// <summary>Named client this host uses to reach the API for its own calls.</summary>
    /// <remarks>
    /// Not <c>"Api"</c>. The WebAssembly application registers a client under that name, pointed at
    /// its own origin, and the two configurations merged when this host registered the browser's
    /// services — leaving sign-in to build the browser's client and fail. The host no longer
    /// registers them, and this name no longer invites the same accident.
    /// </remarks>
    public const string ApiClientName = "BffApi";

    /// <summary>
    /// Maps the endpoints the browser talks to: sign-in, sign-out, and the forwarding proxy.
    /// </summary>
    public static IEndpointRouteBuilder MapBffEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var bff = endpoints.MapGroup("/bff").AddEndpointFilter(RejectCrossSiteRequests);

        // Sign-in and registration share one per-visitor window: the lockout bounds the guesses at
        // one account, and this bounds how many accounts one visitor can try or open (ADR 0156).
        bff.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting(BffExtensions.AccountWindowPolicy);

        bff.MapPost("/register", RegisterAsync)
            .AllowAnonymous()
            .RequireRateLimiting(BffExtensions.AccountWindowPolicy);

        // The recovery pair shares one per-visitor window: asking for a link costs the platform
        // an email, and redeeming one is the other half of the same conversation (ADR 0084).
        bff.MapPost("/forgot-password", ForgotPasswordAsync)
            .AllowAnonymous()
            .RequireRateLimiting(BffExtensions.RecoveryWindowPolicy);

        bff.MapPost("/reset-password", ResetPasswordAsync)
            .AllowAnonymous()
            .RequireRateLimiting(BffExtensions.RecoveryWindowPolicy);

        // Anonymous like the reset redemption, and for the same arrival: the visitor comes from
        // their inbox, and the session cookie is SameSite=Strict, so even a signed-in trainer
        // lands here bare. It shares the account doors' window: guessing 256 bits is no plan, but
        // no anonymous door of an account is left unbounded (ADR 0156).
        bff.MapPost("/verify-email", VerifyEmailAsync)
            .AllowAnonymous()
            .RequireRateLimiting(BffExtensions.AccountWindowPolicy);

        // The cast is load-bearing. LogoutAsync takes one HttpContext and returns a Task, which is
        // RequestDelegate's shape exactly, and that overload wins over the route-handler one: the
        // returned IResult is discarded — hence a 200 where 204 was written — and, far worse, the
        // request never goes through the route-handler pipeline, so the group's forgery filter does
        // not apply to it. A cross-site POST could sign the user out. The compiler warns (ASP0016)
        // and the warning is easy to read past; the suite now asks for the 403 directly.
        //
        // The other two are safe by accident of shape: GetUser returns IResult rather than a Task,
        // and LoginAsync takes parameters RequestDelegate has no room for.
        bff.MapPost("/logout", (Delegate)LogoutAsync).RequireAuthorization();

        // Beside sign-out for the same reason sign-in sits here: the erasure is an account
        // conversation, it needs the token this host keeps, and the session over an erased
        // account must die with it — one endpoint does the forward and the sign-out as one
        // gesture (ADR 0085).
        bff.MapPost("/erase-account", EraseAccountAsync).RequireAuthorization();

        // The other account conversation that changes the session itself: becoming a trainer
        // hands back a token that names the trainer, and the cookie must carry it, or the browser
        // would keep a member's session over a trainer's account until the next sign-in (ADR 0126).
        bff.MapPost("/become-trainer", BecomeTrainerAsync).RequireAuthorization();

        bff.MapGet("/user", GetUser).AllowAnonymous();

        bff.MapGet("/turnstile", GetTurnstileSettings).AllowAnonymous();

        // Anonymous like the identity read: choosing a language is something a visitor does
        // before anything else, and tying it to a session would reset the choice at the door.
        bff.MapPost("/culture", SetCulture).AllowAnonymous();

        // Outside the /bff group, at the address the proxy used to forward: the template outranks
        // the catch-all route, so every contact message lands here and none slips past the token
        // judgment below (ADR 0083). The forgery guard still applies — the /api middleware demands
        // the application's header on every write — and the per-visitor window moves here with the
        // endpoint, since this is now where the visitor's messages arrive.
        endpoints.MapPost(
                $"{BffExtensions.ApiPrefix}/{BffExtensions.AnonymousSegment}/trainers/{{trainerId:guid}}/contact",
                ContactTrainerAsync)
            .AllowAnonymous()
            .RequireRateLimiting(BffExtensions.ContactWindowPolicy);

        // The closed door under the account's segment: the proxy forwards the actions it names, and
        // everything else there is answered here and never reaches the API (BFF-05). The order is
        // written out because it stands between two of the proxy's routes.
        endpoints.Map(
                $"{BffExtensions.ApiPrefix}/{BffExtensions.AccountSegment}/{{**rest}}",
                () => Results.NotFound())
            .RequireAuthorization()
            .WithOrder(BffExtensions.ClosedAccountDoorOrder);

        return endpoints;
    }

    /// <summary>
    /// Refuses anything that did not come from this application's own front end.
    /// </summary>
    private static async ValueTask<object?> RejectCrossSiteRequests(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        if (!BffExtensions.IsFromThisApplication(context.HttpContext.Request))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        return await next(context);
    }

    /// <summary>
    /// Forwards the caller's password to the erasure endpoint and, when the account is gone,
    /// closes the session that asked.
    /// </summary>
    /// <remarks>
    /// The first of this host's own endpoints to call the API as somebody: the proxy attaches
    /// the token to forwarded traffic, but this call is not forwarded — the sign-out has to
    /// happen here, on the way back — so the token is read from the cookie's ticket and
    /// attached by hand. A refusal passes through verbatim, problem body and status alike, so
    /// the form can key the wrong-password message to its field (ADR 0085).
    /// </remarks>
    private static async Task<IResult> EraseAccountAsync(
        EraseAccountHttpRequest request,
        IHttpClientFactory httpClientFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ApiClientName);

        var token = await httpContext.GetTokenAsync(BffExtensions.AccessTokenName);

        using var forward = new HttpRequestMessage(HttpMethod.Post, "/Auth/erase-account")
        {
            Content = JsonContent.Create(request),
        };
        forward.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.SendAsync(forward, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            // The account is gone; a cookie session over it would be a session about nothing.
            await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            return Results.NoContent();
        }

        var problem = await response.Content.ReadAsStringAsync(cancellationToken);

        return Results.Content(
            problem,
            response.Content.Headers.ContentType?.ToString(),
            statusCode: (int)response.StatusCode);
    }

    /// <summary>
    /// Exchanges credentials for a cookie. The token stays here.
    /// </summary>
    private static async Task<IResult> LoginAsync(
        LoginHttpRequest credentials,
        IHttpClientFactory httpClientFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ApiClientName);

        var response = await client.PostAsJsonAsync("/Auth/login", credentials, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            // The API's own verdict is passed through — a wrong password is its judgment to make.
            // Its problem document is not: it describes a call the browser never made, to an
            // address it does not know. The status is the part that means something here.
            return Results.StatusCode((int)response.StatusCode);
        }

        var body = await response.Content.ReadFromJsonAsync<LoginHttpResponse>(cancellationToken);

        if (string.IsNullOrWhiteSpace(body?.Token))
        {
            return Results.Problem("The API accepted the credentials but returned no token.");
        }

        await SignInWithAsync(httpContext, body.Token);

        return Results.NoContent();
    }

    /// <summary>
    /// Makes the signed-in member a trainer, and moves the session onto the token that says so.
    /// </summary>
    /// <remarks>
    /// The API answers the new trainer with a fresh token, because the member's names no trainer
    /// and the trainer surface reads nothing else (ADR 0126). That token never reaches the
    /// browser: it replaces the one this host keeps, exactly as signing in would have stored it.
    /// A refusal passes through verbatim, problem body and status alike, so the form can show the
    /// API's own sentence about a refused name or address.
    /// </remarks>
    private static async Task<IResult> BecomeTrainerAsync(
        BecomeTrainerHttpRequest request,
        IHttpClientFactory httpClientFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ApiClientName);

        using var forward = new HttpRequestMessage(HttpMethod.Post, "/Auth/become-trainer")
        {
            Content = JsonContent.Create(request),
        };
        forward.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", await httpContext.GetTokenAsync(BffExtensions.AccessTokenName));

        var response = await client.SendAsync(forward, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return Results.Content(
                await response.Content.ReadAsStringAsync(cancellationToken),
                response.Content.Headers.ContentType?.ToString(),
                statusCode: (int)response.StatusCode);
        }

        var body = await response.Content.ReadFromJsonAsync<BecomeTrainerHttpResponse>(cancellationToken);

        if (string.IsNullOrWhiteSpace(body?.Token))
        {
            return Results.Problem("The API made the trainer but returned no token.");
        }

        await SignInWithAsync(httpContext, body.Token);

        return Results.NoContent();
    }

    // One way to turn the API's token into this host's session, for signing in and for becoming a
    // trainer alike.
    private static async Task SignInWithAsync(HttpContext httpContext, string accessToken)
    {
        var token = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);

        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(Canonical(token.Claims), CookieAuthenticationDefaults.AuthenticationScheme));

        var properties = new AuthenticationProperties
        {
            // The cookie dies with the token it carries. Left to the default — fourteen days,
            // sliding — the session would outlive the token by a wide margin, and the user would
            // stay apparently signed in while every forwarded call came back 401. There is no
            // refresh token to reach for: the API issues one credential, with one lifetime.
            ExpiresUtc = token.ValidTo,
            IsPersistent = false
        };
        properties.StoreTokens([new AuthenticationToken { Name = BffExtensions.AccessTokenName, Value = accessToken }]);

        await httpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme, principal, properties);
    }

    /// <summary>
    /// Creates an account, on behalf of a visitor who by definition has no session yet.
    /// </summary>
    /// <remarks>
    /// Unlike sign-in, the API's problem document is passed through, body and content type alike:
    /// it describes the very fields the browser submitted — a taken username, a refused password —
    /// and the form reads the per-field messages out of it. The 201 is passed without its
    /// <c>Location</c>: the address points into the API's own origin, which the browser cannot
    /// reach, and the page navigates to sign-in rather than to the account it just opened.
    /// </remarks>
    private static async Task<IResult> RegisterAsync(
        RegisterHttpRequest registration,
        IHttpClientFactory httpClientFactory,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ApiClientName);

        var response = await client.PostAsJsonAsync("/Auth/register", registration, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return Results.StatusCode(StatusCodes.Status201Created);
        }

        var problem = await response.Content.ReadAsStringAsync(cancellationToken);

        return Results.Content(
            problem,
            response.Content.Headers.ContentType?.ToString(),
            statusCode: (int)response.StatusCode);
    }

    /// <summary>
    /// Passes a password-reset request on to the API, and its answer back — a status and nothing
    /// more.
    /// </summary>
    /// <remarks>
    /// Sign-in's passthrough shape rather than registration's, because there is nothing to read:
    /// the API answers <c>202</c> with no body whether or not the address names an account
    /// (ADR 0084), and the page's confirmation sentence is the same for everyone. Not forwarded
    /// by the proxy for registration's own reason — the anonymous family stays exactly the
    /// catalog's (ADR 0062).
    /// </remarks>
    private static async Task<IResult> ForgotPasswordAsync(
        ForgotPasswordHttpRequest request,
        IHttpClientFactory httpClientFactory,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ApiClientName);

        var response = await client.PostAsJsonAsync("/Auth/forgot-password", request, cancellationToken);

        return Results.StatusCode((int)response.StatusCode);
    }

    /// <summary>
    /// Passes a reset-link redemption on to the API, problem document and all.
    /// </summary>
    /// <remarks>
    /// Registration's passthrough shape rather than sign-in's: the API's refusals describe the
    /// very fields the browser submitted — the one generic sentence for a dead link, Identity's
    /// own words for a refused password — and the form reads the per-field messages out of the
    /// document (ADR 0084).
    /// </remarks>
    private static async Task<IResult> ResetPasswordAsync(
        ResetPasswordHttpRequest request,
        IHttpClientFactory httpClientFactory,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ApiClientName);

        var response = await client.PostAsJsonAsync("/Auth/reset-password", request, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return Results.StatusCode(StatusCodes.Status204NoContent);
        }

        var problem = await response.Content.ReadAsStringAsync(cancellationToken);

        return Results.Content(
            problem,
            response.Content.Headers.ContentType?.ToString(),
            statusCode: (int)response.StatusCode);
    }

    /// <summary>
    /// Passes a verification-link redemption on to the API, and its answer back — a status and
    /// nothing more.
    /// </summary>
    /// <remarks>
    /// Sign-in's passthrough shape rather than the reset redemption's, deliberately: the API's
    /// one refusal is one fixed sentence for every way a link can be dead, and the page renders
    /// its own localized version of it — a problem document naming a field the browser never
    /// submitted would be dead weight on the wire (ADR 0090). The status is the whole verdict:
    /// 204, the address is proven; 400, the link is dead.
    /// </remarks>
    private static async Task<IResult> VerifyEmailAsync(
        VerifyEmailHttpRequest request,
        IHttpClientFactory httpClientFactory,
        CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(ApiClientName);

        var response = await client.PostAsJsonAsync("/Auth/verify-email", request, cancellationToken);

        return Results.StatusCode((int)response.StatusCode);
    }

    /// <summary>
    /// Carries a visitor's message to the API, once their Turnstile token holds up.
    /// </summary>
    /// <remarks>
    /// The token rides a header rather than the body, so what is forwarded is exactly the contract
    /// the API publishes — the API never learns a challenge existed (ADR 0083). A missing token is
    /// refused without asking Cloudflare anything, and a refused one answers the same 403, worded
    /// for the person who sees it: a visitor whose widget expired, not only a bot. The API's own
    /// verdicts — the 404 of a trainer the catalog will not show, the 400 of a malformed message,
    /// the 429 of a buried recipient — pass through body and status alike, because the form reads
    /// the per-field messages out of the problem document the way registration's does.
    /// <para>
    /// With no key pair configured there is no judgment to make: an operator who supplied neither
    /// key chose to run without the challenge, and the message is forwarded as it was before the
    /// challenge existed — the honeypot and both rate windows still standing (ADR 0082, ADR 0083).
    /// </para>
    /// </remarks>
    private static async Task<IResult> ContactTrainerAsync(
        Guid trainerId,
        ContactTrainerHttpRequest message,
        [FromHeader(Name = BffContract.TurnstileTokenHeader)] string? turnstileToken,
        ITurnstileVerifier turnstile,
        IOptions<TurnstileOptions> options,
        IHttpClientFactory httpClientFactory,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (options.Value.IsConfigured
            && (string.IsNullOrWhiteSpace(turnstileToken)
                || !await turnstile.IsGenuineAsync(
                    turnstileToken,
                    httpContext.Connection.RemoteIpAddress?.ToString(),
                    cancellationToken)))
        {
            return Results.Problem(
                title: "The anti-robot check did not pass.",
                detail: "Complete the check in the form and send your message again.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var client = httpClientFactory.CreateClient(ApiClientName);

        var response = await client.PostAsJsonAsync(
            $"/{BffExtensions.AnonymousSegment}/trainers/{trainerId}/contact",
            message,
            cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return Results.StatusCode(StatusCodes.Status202Accepted);
        }

        var problem = await response.Content.ReadAsStringAsync(cancellationToken);

        return Results.Content(
            problem,
            response.Content.Headers.ContentType?.ToString(),
            statusCode: (int)response.StatusCode);
    }

    /// <summary>
    /// The public half of the Turnstile key pair, for the widget to render with.
    /// </summary>
    /// <remarks>
    /// The browser has to be told the site key somehow, and the WebAssembly application carries no
    /// configuration of its own (ADR 0035): this endpoint is the one channel, anonymous because the
    /// key is public by design — it is in the page source of every site that renders the widget.
    /// With no pair configured the answer is a null key, which the dialog reads as "no challenge
    /// to render" (ADR 0083); there is always a document, and it always parses, for the reason
    /// <see cref="GetUser"/> gives.
    /// </remarks>
    private static IResult GetTurnstileSettings(IOptions<TurnstileOptions> options) =>
        Results.Ok(new TurnstileSettings(
            options.Value.IsConfigured ? options.Value.SiteKey : null));

    private static async Task<IResult> LogoutAsync(HttpContext httpContext)
    {
        await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        return Results.NoContent();
    }

    /// <summary>
    /// Records the visitor's language in the standard culture cookie, for every request after
    /// this one.
    /// </summary>
    /// <remarks>
    /// The cookie is the persistence (ADR 0088): the server has to know the language before the
    /// first byte of a prerendered page, which rules the browser's own storage out — the theme
    /// lives there and accepts a corrected first paint; a page in the wrong language is not a
    /// flash but a page the visitor cannot read. <c>Lax</c> rather than the session cookie's
    /// <c>Strict</c>, deliberately: a preference must arrive on a navigation from elsewhere, or
    /// the first paint after following a link would be in the wrong language — the very thing
    /// the cookie exists to prevent — and it authenticates nobody, so cross-site arrival risks
    /// nothing. The choice itself answers no content: the page reloads to reboot the runtime in
    /// the chosen language, and the reload is the answer.
    /// </remarks>
    private static async Task<IResult> SetCulture(
        CultureChoice choice,
        HttpContext httpContext,
        IHttpClientFactory httpClientFactory,
        IStringLocalizer<CommonResources> localizer,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(localizer);

        if (!SupportedLanguages.All.Contains(choice.Language, StringComparer.OrdinalIgnoreCase))
        {
            // Diagnostic prose rather than a message the selector can produce — it offers the
            // three supported languages and nothing else — but it leaves by the same door as the
            // rest, so it answers in the same language as the rest (ADR 0091).
            return Results.Problem(
                title: localizer["LanguageNotOffered"],
                detail: localizer["LanguageNotOfferedDetail", string.Join(", ", SupportedLanguages.All)],
                statusCode: StatusCodes.Status400BadRequest);
        }

        // A signed-in visitor states two things at once: which language this browser reads in,
        // and which language their account is written to in. The cookie answers the first and
        // survives sign-out; the account answers the second and survives this browser (ADR 0091).
        // The order matters — the account first, so a refusal leaves the two in agreement rather
        // than a page in one language and a mailbox in another.
        if (!await RecordAccountLanguageAsync(choice, httpContext, httpClientFactory, cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status502BadGateway);
        }

        httpContext.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(choice.Language)),
            new CookieOptions
            {
                Path = "/",
                MaxAge = TimeSpan.FromDays(365),
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
            });

        return Results.NoContent();
    }

    /// <summary>
    /// Tells the API the account's new language, when there is an account to tell.
    /// </summary>
    /// <remarks>
    /// Answers whether the caller may go on. A visitor with no session has nothing to record and
    /// passes; so does one whose ticket the API refuses — a <c>401</c> here means the session is
    /// over, and somebody reading a page while signed out is exactly the anonymous case. Anything
    /// else failed for a reason worth surfacing, and the caller turns it into a refusal rather
    /// than pretending the choice landed.
    /// </remarks>
    private static async Task<bool> RecordAccountLanguageAsync(
        CultureChoice choice,
        HttpContext httpContext,
        IHttpClientFactory httpClientFactory,
        CancellationToken cancellationToken)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return true;
        }

        var token = await httpContext.GetTokenAsync(BffExtensions.AccessTokenName);

        if (string.IsNullOrEmpty(token))
        {
            return true;
        }

        var client = httpClientFactory.CreateClient(ApiClientName);

        using var request = new HttpRequestMessage(HttpMethod.Put, "/Auth/language")
        {
            // The body is written here rather than through the API's contract type: this host
            // references the generated client and not TrainingHub.Shared.Catalog.Api, and one property
            // is not worth a project reference across that seam (ADR 0048's line).
            Content = JsonContent.Create(new { language = choice.Language })
        };

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await client.SendAsync(request, cancellationToken);

        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Unauthorized;
    }

    /// <summary>
    /// Who the caller is, as the cookie says. The front end's only source of identity.
    /// </summary>
    /// <remarks>
    /// Anonymous rather than authorized: "nobody is signed in" is an ordinary answer to this
    /// question, not a failure, and making it a 401 would have every page start by handling an
    /// error.
    /// <para>
    /// A signed-out caller gets a document with no claims rather than a <c>null</c> one. Returning
    /// null looks equivalent and is not: the framework writes *nothing* for a null value, so the
    /// answer is a 200 with an empty body, and reading that as JSON on the other side is an
    /// exception rather than an absence. There is always a document, and it always parses.
    /// </para>
    /// </remarks>
    private static IResult GetUser(HttpContext httpContext)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true)
        {
            return Results.Ok(new BffUser([]));
        }

        return Results.Ok(new BffUser(
            [.. httpContext.User.Claims.Select(claim => new BffClaim(claim.Type, claim.Value))]));
    }

    /// <summary>
    /// Translates the short JWT claim types back to the canonical ones.
    /// </summary>
    /// <remarks>
    /// The API wrote <see cref="ClaimTypes.Name"/> and the serializer shortened it to
    /// <c>unique_name</c>; likewise <c>role</c>. Without undoing that, <c>User.Identity.Name</c> and
    /// <c>AuthorizeView Roles</c> both come up empty, on either side of the cookie. The framework
    /// does this when it *validates* a token, which is not what happens here.
    /// <para>
    /// Not validating is correct: the token was just obtained from the API over a trusted channel,
    /// and the API validates it again on every forwarded call. Reading it only turns it into claims
    /// so the front end can render a name.
    /// </para>
    /// </remarks>
    private static IEnumerable<Claim> Canonical(IEnumerable<Claim> claims) =>
        claims.Select(claim =>
            JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.TryGetValue(claim.Type, out var canonical)
                ? new Claim(canonical, claim.Value, claim.ValueType)
                : claim);
}
