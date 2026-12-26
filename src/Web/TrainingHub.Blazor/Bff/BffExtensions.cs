using System.Threading.RateLimiting;
using TrainingHub.Blazor.Client.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

namespace TrainingHub.Blazor.Bff;

/// <summary>
/// Turns this host into a backend for frontend: it holds the access token and forwards to the API,
/// so the browser never sees a credential it could leak.
/// </summary>
/// <remarks>
/// The front end used to keep its JWT in <c>localStorage</c> and call the API cross-origin. Any
/// script running in the page — including one arriving through a compromised dependency — could
/// read that token and replay it anywhere, for its whole lifetime. A portable credential in reach
/// of every XSS.
/// <para>
/// Now the token lives in an authentication cookie that JavaScript cannot read, the browser talks
/// only to this origin, and this host attaches the token on the way out. The win is not the cookie
/// as such: it is that the token is never in the browser. A cookie carrying a token readable by
/// script would be worth exactly as much as the localStorage it replaced.
/// </para>
/// <para>
/// What this does not do is stop an attacker who already runs script in the page from making
/// authenticated calls — the cookie rides along on requests they trigger. The attack is bounded to
/// the session and this origin instead of yielding a token they can take away.
/// </para>
/// <para>
/// See ADR 0009.
/// </para>
/// </remarks>
public static class BffExtensions
{
    /// <summary>
    /// Name under which the API's access token is kept inside the authentication cookie.
    /// </summary>
    public const string AccessTokenName = "access_token";

    /// <summary>Prefix under which this host forwards to the API.</summary>
    public const string ApiPrefix = "/api";

    private const string ApiBaseAddressKey = "Api:BaseAddress";

    private const string RouteAndClusterId = "api";

    /// <summary>
    /// The segment under the prefix that the proxy forwards without a session (ADR 0062).
    /// </summary>
    /// <remarks>
    /// Public because it is a claim two places have to agree on: this file opens the path, and the
    /// API serves it from a controller that declares no 401 and no 403. An architecture rule reads
    /// both and refuses one widening without the other.
    /// </remarks>
    public const string AnonymousSegment = "Catalog";

    private const string AnonymousRouteId = "catalog";

    /// <summary>
    /// The second segment the proxy forwards without a session: the sessions a training is offered
    /// in, which Scheduling serves to anybody from the same open base (ADR 0128).
    /// </summary>
    public const string OfferedSessionSegment = "OfferedSession";

    private const string OfferedSessionRouteId = "offered-sessions";

    /// <summary>
    /// The third segment the proxy forwards without a session: what participants think of a training
    /// or a trainer, which Scheduling serves to anybody from the same open base (ADR 0223).
    /// </summary>
    public const string ReviewSegment = "Review";

    private const string ReviewRouteId = "reviews";

    /// <summary>
    /// The fourth segment the proxy forwards without a session: reporting a comment, which a visitor does as the trainer
    /// it is about does (ADR 0222).
    /// </summary>
    public const string CommentReportSegment = "CommentReport";

    private const string CommentReportRouteId = "comment-reports";

    /// <summary>
    /// The segment of the account's own conversations, forwarded action by action (BFF-05).
    /// </summary>
    internal const string AccountSegment = "Auth";

    /// <summary>
    /// Where the closed account door stands: after the account actions this host forwards, before
    /// the general route.
    /// </summary>
    internal const int ClosedAccountDoorOrder = 2;

    /// <summary>
    /// The rate-limiter policy bounding how many messages one visitor can send (ADR 0082).
    /// </summary>
    /// <remarks>
    /// The sender-side half of the contact form's anti-abuse pair, and it lives on this host
    /// because only this host can see the sender: the BFF terminates the browser's connection, so
    /// the remote address here is the visitor's own, where the API sees every caller wearing this
    /// proxy's. The API holds the other half — a window around the recipient. The endpoint it
    /// bounds is the BFF's own contact endpoint (ADR 0083), not a proxied route: the proxy
    /// forwards no contact path at all.
    /// </remarks>
    public const string ContactWindowPolicy = "contact-per-visitor";

    // Five messages a minute is a person writing, and well past it: the form takes longer than
    // twelve seconds to fill honestly. QueueLimit stays zero because a queued refusal is a slower
    // refusal, not an admission.
    private const int ContactPermitsPerWindow = 5;

    private static readonly TimeSpan ContactWindow = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The rate-limiter policy bounding how often one visitor can work the recovery flow
    /// (ADR 0084).
    /// </summary>
    /// <remarks>
    /// One shared window over both recovery endpoints, per visitor address for the reason the
    /// contact window is: only this host sees the visitor. Asking for a link costs the platform
    /// an email, so the window is what stands between one address and a mail bomb — and, because
    /// every new link kills the previous one, between an attacker and a victim who can never
    /// finish resetting. Redeeming shares the budget because a human completes the whole flow in
    /// two or three requests, while guessing a 256-bit token is not a plan the window needs to
    /// account for.
    /// </remarks>
    public const string RecoveryWindowPolicy = "account-recovery-per-visitor";

    // Ten requests in fifteen minutes absorbs typos, a re-request and a policy-refused password
    // with room to spare, and caps a single address at under a thousand emails a day.
    private const int RecoveryPermitsPerWindow = 10;

    private static readonly TimeSpan RecoveryWindow = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The per-visitor window on signing in, registering and redeeming a verification link (ADR 0156).
    /// </summary>
    /// <remarks>
    /// The lockout bounds the guesses at one account; this bounds how many accounts one visitor
    /// can try, how many one visitor can open, and how many verification links one visitor can
    /// try. It sits here for the contact window's reason:
    /// this host sees the visitor's own address, and the API behind it sees only this host's.
    /// </remarks>
    public const string AccountWindowPolicy = "account-doors-per-visitor";

    /// <summary>How many sign-ins, registrations and redemptions one visitor may attempt in a window.</summary>
    public const int AccountPermitsPerWindow = 10;

    private static readonly TimeSpan AccountWindow = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The per-visitor window on reporting comments (ADR 0222).
    /// </summary>
    /// <remarks>
    /// Anybody may report, so this window stands between one visitor and an administration asked to read every comment on
    /// the platform. It sits here for the contact window's reason: only this host sees the visitor's own address.
    /// </remarks>
    public const string CommentReportWindowPolicy = "comment-reports-per-visitor";

    /// <summary>How many comments one visitor may report in a window.</summary>
    public const int CommentReportPermitsPerWindow = 10;

    private static readonly TimeSpan CommentReportWindow = TimeSpan.FromMinutes(15);

    // YARP's own AuthorizationConstants are internal, so the policies are named by their literals
    // here — as the authenticated route has always done. The comparison is case-insensitive.
    private const string DefaultPolicy = "default";

    private const string AnonymousPolicy = "anonymous";

    /// <summary>
    /// Registers cookie authentication and the reverse proxy that fronts the API.
    /// </summary>
    public static IServiceCollection AddBff(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var apiBaseAddress = configuration[ApiBaseAddressKey]
            ?? throw new InvalidOperationException(
                $"Missing configuration value '{ApiBaseAddressKey}'. The BFF forwards to the API " +
                "and has no sensible default: a localhost address in production would fail " +
                "obscurely, and silently.");

        services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                // Not readable by script: the entire point of moving off localStorage.
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                // Strict rather than Lax: nothing in this application expects to arrive
                // authenticated from another site, so there is no flow to accommodate.
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.Name = "__Host-bff";

                // The cookie dies with the token it carries, and nothing extends it. Sliding is on
                // by default: the handler renews the ticket once past half its window, granting a
                // fresh full window each time — so the session outlives the JWT it was cut from,
                // and the user stays apparently signed in while every forwarded call comes back
                // 401. ADR 0009 says this is off; until now only the ExpiresUtc half of that
                // sentence was written. There is no refresh token to reach for: the API issues one
                // credential, with one lifetime, and the honest end of it is signing in again.
                options.SlidingExpiration = false;

                // The caller is a fetch client, not a navigating browser. Answer status codes
                // rather than redirecting to a login page that does not exist server-side.
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
            });

        services.AddAuthorization();

        services.AddRateLimiter(options =>
        {
            // A refusal answers 429 and nothing else, like the API's own window: no Retry-After,
            // because telling a script when to come back is doing its scheduling for it (ADR 0082).
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy(ContactWindowPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    // The visitor's own address — real on this host, and the whole reason the
                    // window sits here rather than on the API (ADR 0082).
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = ContactPermitsPerWindow,
                        Window = ContactWindow,
                        QueueLimit = 0
                    }));

            options.AddPolicy(AccountWindowPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = AccountPermitsPerWindow,
                        Window = AccountWindow,
                        QueueLimit = 0
                    }));

            options.AddPolicy(RecoveryWindowPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = RecoveryPermitsPerWindow,
                        Window = RecoveryWindow,
                        QueueLimit = 0
                    }));

            options.AddPolicy(CommentReportWindowPolicy, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = CommentReportPermitsPerWindow,
                        Window = CommentReportWindow,
                        QueueLimit = 0
                    }));
        });

        // The API client this host uses for the endpoints it serves itself — sign-in, mostly.
        // Forwarded traffic does not go through it; YARP handles that. The culture handler rides
        // every call under this name, the prerendering read clients included, so a page fetched
        // during the prerendered pass is asked for in the language the page is answered in.
        services.AddHttpContextAccessor();
        services.AddTransient<CultureForwardingHandler>();
        services.AddHttpClient(BffEndpoints.ApiClientName, client =>
                client.BaseAddress = new Uri(apiBaseAddress))
            .AddHttpMessageHandler<CultureForwardingHandler>();

        services.AddOptions<TurnstileOptions>()
            .Bind(configuration.GetSection(TurnstileOptions.SectionName))
            // Both keys or neither: absent, the challenge is off by decision (ADR 0083), where
            // half a pair is not a smaller configuration but a broken one, refused before the
            // first visitor finds out (ADR 0033).
            .Validate(
                turnstile => string.IsNullOrWhiteSpace(turnstile.SiteKey)
                    == string.IsNullOrWhiteSpace(turnstile.SecretKey),
                $"'{TurnstileOptions.SectionName}:SiteKey' and " +
                $"'{TurnstileOptions.SectionName}:SecretKey' travel as a pair or not at all.")
            .ValidateOnStart();

        // Cloudflare's own origin, pinned here rather than configured: there is exactly one place
        // this question can be asked, and an option would only invite pointing the guard at a
        // service that answers yes to everything.
        services.AddHttpClient(TurnstileVerifier.ClientName, client =>
            client.BaseAddress = new Uri("https://challenges.cloudflare.com"));
        services.AddSingleton<ITurnstileVerifier, TurnstileVerifier>();

        services
            .AddReverseProxy()
            .LoadFromMemory(BuildRoutes(), BuildClusters(apiBaseAddress))
            .AddTransforms(context =>
            {
                context.AddRequestTransform(async transform =>
                {
                    // The whole point of the proxy: the credential is attached here, server-side,
                    // from the cookie — never handed to the page that triggered the call.
                    var token = await transform.HttpContext.GetTokenAsync(AccessTokenName);

                    if (!string.IsNullOrEmpty(token))
                    {
                        transform.ProxyRequest.Headers.Authorization =
                            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    }
                });

                context.AddRequestTransform(transform =>
                {
                    // The API reads Accept-Language alone, so the culture this host resolved — the
                    // visitor's cookie choice first of all — is restated in that header before the
                    // request crosses. Without this, a caller who chose French over an English
                    // browser would read French pages around English error sentences (ADR 0088).
                    var culture = transform.HttpContext.Features.Get<IRequestCultureFeature>();

                    if (culture is not null)
                    {
                        transform.ProxyRequest.Headers.AcceptLanguage.Clear();
                        transform.ProxyRequest.Headers.AcceptLanguage.ParseAdd(
                            culture.RequestCulture.UICulture.Name);
                    }

                    return ValueTask.CompletedTask;
                });
            });

        return services;
    }

    /// <summary>
    /// Puts the BFF in the pipeline: authentication, the forgery guard, then the proxy.
    /// </summary>
    public static WebApplication UseBff(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // Before authentication, deliberately. Forwarded calls need the same forgery guard as the
        // endpoints below — more so, since they are the ones that write — and a request that should
        // not have been made is worth refusing before any work is done on it. The proxy has no
        // endpoint filter to hang this on, so it is ordinary middleware, scoped to the prefix.
        // Routing reads a path without regard to case, so the guard does too (BFF-06).
        //
        // Two ways to be admitted, and the second is not a weakening (ADR 0063). A request either
        // carries the header this application sets, or is a safe read the browser itself says came
        // from here. The header alone was not enough: an <img> cannot set one, which the contract
        // below gives as the control's strength and which is just as true of our own portraits —
        // every one of them was refused 403 before reaching the API.
        app.UseWhen(
            context => context.Request.Path.StartsWithSegments(ApiPrefix, StringComparison.OrdinalIgnoreCase),
            branch => branch.Use(async (context, next) =>
            {
                if (!IsFromThisApplication(context.Request) && !IsSafeSameOriginRead(context.Request))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return;
                }

                await next(context);
            }));

        app.UseAuthentication();
        app.UseAuthorization();

        // After authorization, before the endpoints run: the contact endpoint names a rate-limiter
        // policy, and naming one is inert until this middleware is in the pipeline.
        app.UseRateLimiter();

        app.MapBffEndpoints();
        app.MapReverseProxy();

        return app;
    }

    /// <summary>
    /// Whether the request carries this application's marker header.
    /// </summary>
    /// <remarks>
    /// See <see cref="BffContract.RequestedWithHeader"/> for why a header is the control.
    /// </remarks>
    internal static bool IsFromThisApplication(HttpRequest request) =>
        string.Equals(
            request.Headers[BffContract.RequestedWithHeader],
            BffContract.RequestedWithValue,
            StringComparison.Ordinal);

    /// <summary>
    /// The header a browser sets itself to say where a request came from.
    /// </summary>
    /// <remarks>
    /// Private to this file rather than declared in <see cref="BffContract"/>, which holds what the
    /// front end and the BFF <em>agree</em> on. This is not an agreement between them: it is a fact
    /// about the browser, and the front end never sets it.
    /// </remarks>
    private const string FetchSiteHeader = "Sec-Fetch-Site";

    /// <summary>The value that means "this application's own origin asked for it".</summary>
    private const string SameOrigin = "same-origin";

    /// <summary>
    /// Whether this is a safe read the browser itself attests came from this origin.
    /// </summary>
    /// <remarks>
    /// The second way past the guard, and it exists because the first cannot cover a subresource:
    /// an <c>&lt;img&gt;</c>, a stylesheet or a preload is issued by the browser and carries no
    /// header this application chose. <c>Sec-Fetch-Site</c> is issued by the browser too, and its
    /// name is on the forbidden list — script cannot set or overwrite it — so a page cannot claim
    /// <c>same-origin</c> for a request that did not originate here (ADR 0063).
    /// <para>
    /// <b>Safe methods only.</b> A write is what this guard was built for, and no attestation of
    /// origin excuses one: the header stays the only thing that admits a POST. Restricting the
    /// relaxation to reads is what makes it a correction rather than a hole.
    /// </para>
    /// <para>
    /// A browser too old to send <c>Sec-Fetch-*</c> falls through to the header and is refused,
    /// which costs it images and no function.
    /// </para>
    /// </remarks>
    internal static bool IsSafeSameOriginRead(HttpRequest request) =>
        (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        && string.Equals(request.Headers[FetchSiteHeader], SameOrigin, StringComparison.Ordinal);

    // No contact route, and its absence is the decision (ADR 0083): the one write on the catalog's
    // family is answered by this host's own endpoint, which stands at the same address and judges
    // the visitor's Turnstile token before anything is forwarded. A proxied contact path would be a
    // door around that judgment — the endpoint's template outranks the catch-all below, and a rule
    // holds this table to naming no contact path at all.
    private static IReadOnlyList<RouteConfig> BuildRoutes() =>
    [
        // The public catalog, and the sessions it offers. Each Order written out: leaving the choice to
        // route precedence would make a narrower path's priority an accident of the framework
        // rather than a decision (ADR 0062).
        new RouteConfig
        {
            RouteId = AnonymousRouteId,
            ClusterId = RouteAndClusterId,
            Order = 1,
            // No policy to satisfy, and none needed: what sits behind this path is the one
            // controller base that declares no 401 and no 403, so the API is the authority on who
            // may read it. The token transform below is unchanged and simply adds no header when
            // there is no session — a signed-in visitor's catalog call still carries their token.
            AuthorizationPolicy = AnonymousPolicy,
            Match = new RouteMatch { Path = $"{ApiPrefix}/{AnonymousSegment}/{{**catch-all}}" }
        }
        .WithTransformPathRemovePrefix(ApiPrefix),

        // The sessions a training is offered in, for the same reason and with the same order: a
        // visitor reads the dates before deciding to sign in (ADR 0128).
        new RouteConfig
        {
            RouteId = OfferedSessionRouteId,
            ClusterId = RouteAndClusterId,
            Order = 1,
            AuthorizationPolicy = AnonymousPolicy,
            Match = new RouteMatch { Path = $"{ApiPrefix}/{OfferedSessionSegment}/{{**catch-all}}" }
        }
        .WithTransformPathRemovePrefix(ApiPrefix),

        // The ratings and comments on the two public pages, read before anybody signs in (ADR 0223).
        new RouteConfig
        {
            RouteId = ReviewRouteId,
            ClusterId = RouteAndClusterId,
            Order = 1,
            AuthorizationPolicy = AnonymousPolicy,
            Match = new RouteMatch { Path = $"{ApiPrefix}/{ReviewSegment}/{{**catch-all}}" }
        }
        .WithTransformPathRemovePrefix(ApiPrefix),

        // The one write the proxy itself forwards for a visitor without a session, so it carries its own window (ADR 0222).
        // Deciding about a report stays under the administration's path, on the general route below.
        new RouteConfig
        {
            RouteId = CommentReportRouteId,
            ClusterId = RouteAndClusterId,
            Order = 1,
            AuthorizationPolicy = AnonymousPolicy,
            RateLimiterPolicy = CommentReportWindowPolicy,
            Match = new RouteMatch { Path = $"{ApiPrefix}/{CommentReportSegment}/{{**catch-all}}" }
        }
        .WithTransformPathRemovePrefix(ApiPrefix),

        // The account actions the front end calls through the proxy, each named with its method.
        // Whatever else sits under the segment stops at the closed door BffEndpoints maps, so a new
        // account action waits here until somebody decides it (BFF-05). The names are the API's: a
        // forwarded action renamed there must be renamed here, or it answers 404.
        AccountRoute(HttpMethods.Get, "me"),
        AccountRoute(HttpMethods.Put, "language"),
        AccountRoute(HttpMethods.Post, "change-password"),
        AccountRoute(HttpMethods.Post, "resend-verification"),

        new RouteConfig
        {
            RouteId = RouteAndClusterId,
            ClusterId = RouteAndClusterId,
            Order = 3,
            // Authorization is required here rather than left to the API: for everything but the
            // four open families above, an anonymous call would be forwarded without a token and answered
            // 401 anyway, one network hop later.
            AuthorizationPolicy = DefaultPolicy,
            Match = new RouteMatch { Path = $"{ApiPrefix}/{{**catch-all}}" }
        }
        .WithTransformPathRemovePrefix(ApiPrefix)
    ];

    private static RouteConfig AccountRoute(string method, string action) =>
        new RouteConfig
        {
            RouteId = $"account-{action}",
            ClusterId = RouteAndClusterId,
            Order = 1,
            AuthorizationPolicy = DefaultPolicy,
            Match = new RouteMatch
            {
                Path = $"{ApiPrefix}/{AccountSegment}/{action}",
                Methods = [method]
            }
        }
        .WithTransformPathRemovePrefix(ApiPrefix);

    private static IReadOnlyList<ClusterConfig> BuildClusters(string apiBaseAddress) =>
    [
        new ClusterConfig
        {
            ClusterId = RouteAndClusterId,
            Destinations = new Dictionary<string, DestinationConfig>
            {
                ["api"] = new DestinationConfig { Address = apiBaseAddress }
            }
        }
    ];
}
