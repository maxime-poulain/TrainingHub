using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.Blazor.Client.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace TrainingHub.Blazor.Bff.Tests;

/// <summary>
/// What ADR 0009 claims, asserted.
/// </summary>
/// <remarks>
/// Every claim in that record is about something the code cannot show on its own: that the token
/// reaches the API and not the browser, that a forged request is refused, that signing out ends the
/// session rather than merely forgetting it. Each of those was a paragraph asking to be believed.
/// <para>
/// A host per test rather than a shared fixture. There is no database here and startup is cheap,
/// and the tests assert on what the API was *not* sent — which is only meaningful when nothing
/// else has talked to it.
/// </para>
/// </remarks>
public sealed class BffTests : IDisposable
{
    private const string LoginPath = "bff/login";
    private const string RegisterPath = "bff/register";

    private const string ForgotPasswordPath = "bff/forgot-password";

    private const string ResetPasswordPath = "bff/reset-password";
    private const string VerifyEmailPath = "bff/verify-email";
    private const string EraseAccountPath = "bff/erase-account";
    private const string BecomeTrainerPath = "bff/become-trainer";
    private const string UserPath = "bff/user";
    private const string LogoutPath = "bff/logout";
    private const string ForwardedPath = "api/Trainer/me";
    private const string AnonymousPath = "api/Catalog/trainings";
    private const string CulturePath = "bff/culture";

    private readonly BffFactory _factory = new();
    private readonly HttpClient _browser;
    private readonly string _token = BffFactory.IssueToken();

    /// <summary>
    /// Bff tests.
    /// </summary>
    public BffTests()
    {
        _browser = _factory.CreateBrowser();
        _factory.LoginApi.Respond = _ => RecordingHandler.Ok($$"""{"token":"{{_token}}"}""");
    }

    /// <summary>
    /// Dispose.
    /// </summary>
    public void Dispose()
    {
        _browser.Dispose();
        _factory.Dispose();
    }

    // ---------------------------------------------------------------- the page itself

    /// <summary>
    /// The application is still served.
    /// </summary>
    [Fact]
    public async Task The_application_is_still_served()
    {
        var response = await _browser.GetAsync("/");

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "the host stopped registering the browser's services — those describe the other side " +
            "of this one, and registering them collided with its own API client");
    }

    /// <summary>
    /// The catalog page is prerendered for a visitor with no session.
    /// </summary>
    /// <remarks>
    /// The whole point of ADR 0072, observed from outside: the response to a plain GET carries the
    /// page's own words as HTML, before any WebAssembly runs — which is all a crawler ever reads.
    /// It doubles as the proof that the host can resolve everything the page and the layout
    /// inject, which is the half of prerendering that fails at runtime rather than at build time.
    /// </remarks>
    [Fact]
    public async Task The_catalog_page_is_prerendered_for_a_visitor_with_no_session()
    {
        var response = await _browser.GetAsync("/catalog");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("Trainings on offer",
            "the catalog's first paint is served as HTML, for the crawler ADR 0062 invited (ADR 0072)");
    }

    /// <summary>
    /// The front door is the prerendered catalog.
    /// </summary>
    /// <remarks>
    /// The root serves the catalog itself — same page, same head — so a visitor's first address
    /// is the shelf and a crawler reading <c>/</c> gets the catalog's own words as HTML
    /// (ADR 0074). The canonical still names <c>/catalog</c>: two addresses, one page, and the
    /// head says which one is the page.
    /// </remarks>
    [Fact]
    public async Task The_front_door_is_the_prerendered_catalog()
    {
        var response = await _browser.GetAsync("/");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("Trainings on offer",
            "the root is the catalog now, prerendered like the rest of the family (ADR 0074)");
        html.Should().Contain("https://localhost/catalog",
            "the canonical keeps naming /catalog, so the two addresses stay one page to an index");
    }

    /// <summary>
    /// The served page resolves its theme before it is painted.
    /// </summary>
    /// <remarks>
    /// The half of ADR 0077 that only the wire can show. The page a prerendered route serves is
    /// complete and painted the moment it arrives, so whatever decides the palette has to travel
    /// inside it — in the head, ahead of the stylesheets, and before any of this application's C#
    /// exists. A resolver that moved back into a component would still pass every bUnit fact and
    /// still show a light page to somebody who asked for a dark one, for as long as the boot takes.
    /// </remarks>
    [Fact]
    public async Task The_served_page_resolves_its_theme_before_it_is_painted()
    {
        var response = await _browser.GetAsync("/");

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("data-theme",
            "the answer is stamped where a stylesheet can read it (ADR 0077)");
        html.Should().Contain("prefers-color-scheme",
            "a first visit has nothing stored, so the device answers");

        // The sheets are addressed through the asset map, so their names carry a fingerprint and
        // cannot be matched literally. The element that opens them can, and the order is the claim.
        html.IndexOf("data-theme", StringComparison.Ordinal)
            .Should().BeLessThan(html.IndexOf("<link", StringComparison.Ordinal),
                "the resolver runs before the sheets it decides for, or the first paint is a guess");
    }

    /// <summary>
    /// The login page is not prerendered.
    /// </summary>
    /// <remarks>
    /// The other half of the closed set: everything outside the catalog keeps prerender off,
    /// because those screens are interactive controls that a prerendered pass renders inert — a
    /// sign-in form the user can see and type into but that drops the click until WebAssembly
    /// boots. The page's words arriving only after the boot is what "off" looks like from
    /// outside.
    /// </remarks>
    [Fact]
    public async Task The_login_page_is_not_prerendered()
    {
        var response = await _browser.GetAsync("/login");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        (await response.Content.ReadAsStringAsync()).Should().NotContain("have an account",
            "outside the catalog the first paint is the WebAssembly boot, not a prerendered form " +
            "that drops clicks (ADR 0072)");
    }

    /// <summary>
    /// A page that asks for a session opens for whoever follows a link to it.
    /// </summary>
    /// <remarks>
    /// These are the addresses the emails carry. The browser sends no session cookie with a click made
    /// in a webmail, so even a signed-in trainer asks for the page as nobody. The page itself then asks
    /// who they are, and offers the sign-in when they are nobody (BFF-14).
    /// </remarks>
    [Theory]
    [InlineData("/replacements")]
    [InlineData("/account/enrollments/9d1f7f2e-0e4a-4a1e-9f5f-2b3c4d5e6f70")]
    [InlineData("/account/enrollments/9d1f7f2e-0e4a-4a1e-9f5f-2b3c4d5e6f70/feedback")]
    [InlineData("/administration/replacements")]
    public async Task A_link_to_a_guarded_page_opens_the_application_without_a_session(string address)
    {
        var response = await _browser.GetAsync(address);

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "an empty 401 is a blank page, with no way to sign in");
        (await response.Content.ReadAsStringAsync()).Should().Contain("_framework/blazor.web.js",
            "the application boots, and its router asks for the sign-in");
        _factory.LoginApi.Requests.Should().BeEmpty("nothing about the page is read for nobody");
    }

    /// <summary>
    /// A page of the administration opens for a trainer too, and tells them no in words.
    /// </summary>
    [Fact]
    public async Task A_page_the_caller_has_no_authority_for_opens_the_application()
    {
        await SignInAsync();

        var response = await _browser.GetAsync("/administration/trainers");

        response.StatusCode.Should().Be(HttpStatusCode.OK, "an empty 403 is a blank page as well");
        (await response.Content.ReadAsStringAsync()).Should().Contain("_framework/blazor.web.js");
    }

    /// <summary>
    /// Liveness answers healthy to an anonymous caller.
    /// </summary>
    [Fact]
    public async Task Liveness_answers_healthy_to_an_anonymous_caller()
    {
        var response = await _browser.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "every host answers for its own health, and the BFF's share is the framework's " +
            "liveness pair inline (ADR 0037)");
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    // ---------------------------------------------------------------- the crawler's doors

    /// <summary>
    /// Robots names the sitemap and shields the signed in spaces.
    /// </summary>
    /// <remarks>
    /// Fetched bare — no marker header, no <c>Sec-Fetch-Site</c> — because that is how a crawler
    /// arrives, and these doors exist for exactly that caller (ADR 0073).
    /// </remarks>
    [Fact]
    public async Task Robots_names_the_sitemap_and_shields_the_signed_in_spaces()
    {
        var response = await _browser.GetAsync("/robots.txt");

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "a crawler sends none of the application's headers, and this door is outside every guard");
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/plain");

        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("Sitemap: https://localhost/sitemap.xml",
            "the sitemap line is absolute, built from the request's own origin");
        body.Should().Contain("Disallow: /administration/")
            .And.Contain("Disallow: /trainings")
            .And.Contain("Disallow: /profile",
                "the signed-in spaces are empty shells to a caller with no session");
    }

    /// <summary>
    /// The sitemap lists what the catalog offers.
    /// </summary>
    [Fact]
    public async Task The_sitemap_lists_what_the_catalog_offers()
    {
        const string TrainingA = "0f8fad5b-d9cb-469f-a165-70867728950e";
        const string TrainingB = "7c9e6679-7425-40de-944b-e07fc1f90ae7";
        const string Trainer = "9d1f7f2e-0e4a-4a1e-9f5f-2b3c4d5e6f70";

        _factory.LoginApi.Respond = _ => RecordingHandler.Ok(
            $$"""
              {"items":[
                  {"id":"{{TrainingA}}","trainerId":"{{Trainer}}","title":"Alpha"},
                  {"id":"{{TrainingB}}","trainerId":"{{Trainer}}","title":"Beta"}],
               "page":1,"pageSize":100,"totalCount":2,"totalPages":1,"hasNextPage":false}
              """);

        var response = await _browser.GetAsync("/sitemap.xml");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/xml");

        var body = await response.Content.ReadAsStringAsync();

        body.Should().Contain("<loc>https://localhost/catalog</loc>",
            "the listing itself is the first address a crawler should know");
        body.Should().Contain($"<loc>https://localhost/catalog/{TrainingA}</loc>")
            .And.Contain($"<loc>https://localhost/catalog/{TrainingB}</loc>");
        body.Split($"<loc>https://localhost/catalog/trainers/{Trainer}</loc>").Should().HaveCount(2,
            "a trainer with several trainings on offer is one address, not one per row");

        var forwarded = _factory.LoginApi.Requests.Should().ContainSingle().Subject;

        forwarded.Uri!.Query.Should().Contain("PageSize=100",
            "the sitemap reads at the contract's own maximum — the fewest round trips the API allows");
        forwarded.Authorization.Should().BeNull(
            "the catalog's read is published and anonymous (ADR 0059), and the sitemap rides it");
    }

    /// <summary>
    /// The sitemap says unavailable when the api is down.
    /// </summary>
    [Fact]
    public async Task The_sitemap_says_unavailable_when_the_api_is_down()
    {
        _factory.LoginApi.Respond = _ => throw new HttpRequestException("The API is down.");

        var response = await _browser.GetAsync("/sitemap.xml");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable,
            "a sitemap that answers half the truth teaches a crawler that the missing half is gone");
    }

    /// <summary>
    /// A prerendered training page carries its head.
    /// </summary>
    [Fact]
    public async Task A_prerendered_training_page_carries_its_head()
    {
        var trainingId = Guid.NewGuid();
        var trainerId = Guid.NewGuid();
        var photoId = Guid.NewGuid();

        _factory.LoginApi.Respond = _ => RecordingHandler.Ok(
            $$"""
              {"id":"{{trainingId}}","title":"Domain Modeling","trainerId":"{{trainerId}}",
               "trainerName":"Alice Martin","trainerPhotoId":"{{photoId}}","topics":["Design"],
               "description":"Aggregates, invariants and the language they answer to.",
               "prerequisites":"None.","acquiredSkills":"Modeling."}
              """);

        var response = await _browser.GetAsync($"/catalog/{trainingId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("rel=\"canonical\"",
            "the head reaches the prerendered HTML, which is all a crawler ever reads (ADR 0073)");
        html.Should().Contain($"https://localhost/catalog/{trainingId}",
            "the canonical names the bare route, whatever address the page was reached by");
        html.Should().Contain($"https://localhost/portraits/trainings/{trainingId}/{photoId}",
            "og:image points at the crawler's door, not at the /api route whose guard refuses an unfurler");
    }

    /// <summary>
    /// A prerendered trainer page carries its head.
    /// </summary>
    [Fact]
    public async Task A_prerendered_trainer_page_carries_its_head()
    {
        var trainerId = Guid.NewGuid();
        var photoId = Guid.NewGuid();

        _factory.LoginApi.Respond = _ => RecordingHandler.Ok(
            $$"""
              {"id":"{{trainerId}}","firstname":"Alice","lastname":"Martin",
               "bio":"Teaches domain modeling.","photoId":"{{photoId}}",
               "trainings":[{"id":"{{Guid.NewGuid()}}","trainerId":"{{trainerId}}","title":"Alpha"}]}
              """);

        var response = await _browser.GetAsync($"/catalog/trainers/{trainerId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("rel=\"canonical\"")
            .And.Contain($"https://localhost/catalog/trainers/{trainerId}",
                "the person's page describes itself the way the training's does (ADR 0073)");
        html.Should().Contain($"https://localhost/portraits/trainers/{trainerId}/{photoId}",
            "og:image points at the crawler's door here too");
    }

    /// <summary>
    /// A prerendered page leaves the reviews to the browser.
    /// </summary>
    /// <remarks>
    /// An author deletes a comment whenever they want, and a search engine keeps what it was served.
    /// So the HTML holds the place of the reviews and none of their words (ADR 0223).
    /// </remarks>
    [Fact]
    public async Task A_prerendered_page_leaves_the_reviews_to_the_browser()
    {
        _factory.LoginApi.Respond = _ => RecordingHandler.Ok(
            $$"""{"id":"{{Guid.NewGuid()}}","title":"Domain Modeling","trainerId":"{{Guid.NewGuid()}}","trainerName":"Alice Martin","topics":[]}""");

        var html = await (await _browser.GetAsync($"/catalog/{Guid.NewGuid()}")).Content.ReadAsStringAsync();

        html.Should().Contain("Domain Modeling").And.Contain("th-reviews-loading");
        _factory.LoginApi.Requests.Concat(_factory.ProxiedApi.Requests).Should().NotBeEmpty()
            .And.NotContain(request => request.Uri!.AbsolutePath.StartsWith("/Review", StringComparison.Ordinal));
    }

    /// <summary>
    /// A trainer nobody offers is marked noindex.
    /// </summary>
    [Fact]
    public async Task A_trainer_nobody_offers_is_marked_noindex()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/problem+json")
        };

        var response = await _browser.GetAsync($"/catalog/trainers/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("noindex",
            "a profile that answers nothing leaves as HTTP 200, and the tag keeps it out of an index");
        html.Should().NotContain("rel=\"canonical\"");
    }

    /// <summary>
    /// A training nobody offers is marked noindex.
    /// </summary>
    [Fact]
    public async Task A_training_nobody_offers_is_marked_noindex()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/problem+json")
        };

        var response = await _browser.GetAsync($"/catalog/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "the router is a client component with no status to set, and this soft answer is " +
            "exactly why the tag exists");

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("noindex",
            "without the tag, every mistyped or withdrawn identifier is an indexable page (ADR 0073)");
        html.Should().NotContain("rel=\"canonical\"",
            "a canonical on the nothing-here panel would invite the indexing it is meant to prevent");
    }

    /// <summary>
    /// A portrait is served to a caller with no headers.
    /// </summary>
    /// <remarks>
    /// The defect this fact was written against: <c>og:image</c> pointing at the API's own portrait
    /// route answers 403 to exactly its audience, because a link unfurler sends neither the marker
    /// header nor <c>Sec-Fetch-Site</c> — the pinned behavior of the <c>/api</c> guard. The
    /// pass-through is a narrow door beside that guard, not a relaxation of it (ADR 0073).
    /// </remarks>
    [Fact]
    public async Task A_portrait_is_served_to_a_caller_with_no_headers()
    {
        byte[] pixels = [0x89, 0x50, 0x4E, 0x47];

        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(pixels)
            {
                Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png") }
            }
        };

        var trainingId = Guid.NewGuid();
        var photoId = Guid.NewGuid();

        var response = await _browser.GetAsync($"/portraits/trainings/{trainingId}/{photoId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK,
            "a link unfurler fetching og:image sends none of the application's headers");
        response.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        (await response.Content.ReadAsByteArrayAsync()).Should().Equal(pixels);
        response.Headers.CacheControl!.ToString().Should().Contain("immutable",
            "the address carries the photo's identity, so the bytes it answers never change (ADR 0063)");

        var forwarded = _factory.LoginApi.Requests.Should().ContainSingle().Subject;

        forwarded.Uri!.AbsolutePath.Should().Be($"/Catalog/trainings/{trainingId}/photo/{photoId}");
        forwarded.Authorization.Should().BeNull(
            "the portrait is published (ADR 0063); there is no credential to attach and none to require");
    }

    /// <summary>
    /// A trainers portrait is served through its own door.
    /// </summary>
    [Fact]
    public async Task A_trainers_portrait_is_served_through_its_own_door()
    {
        var trainerId = Guid.NewGuid();
        var photoId = Guid.NewGuid();

        var response = await _browser.GetAsync($"/portraits/trainers/{trainerId}/{photoId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        _factory.LoginApi.Requests.Should().ContainSingle()
            .Which.Uri!.AbsolutePath.Should().Be($"/Catalog/trainers/{trainerId}/photo/{photoId}",
                "the trainer's door forwards to the trainer's published route, as the training's does");
    }

    /// <summary>
    /// A portrait the api refuses answers the apis verdict.
    /// </summary>
    [Fact]
    public async Task A_portrait_the_api_refuses_answers_the_apis_verdict()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        var response = await _browser.GetAsync($"/portraits/trainings/{Guid.NewGuid()}/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound,
            "a photo that was replaced answers 404 here for the same reason it does at the API");
        response.Headers.CacheControl.Should().BeNull(
            "a year of immutable is a promise about bytes, and a refusal carries none");
    }

    /// <summary>
    /// A portrait answers unavailable when the api is down.
    /// </summary>
    [Fact]
    public async Task A_portrait_answers_unavailable_when_the_api_is_down()
    {
        _factory.LoginApi.Respond = _ => throw new HttpRequestException("The API is down.");

        var response = await _browser.GetAsync($"/portraits/trainings/{Guid.NewGuid()}/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    // ---------------------------------------------------------------- signing in

    /// <summary>
    /// Login answers a cookie and never the token.
    /// </summary>
    [Fact]
    public async Task Login_answers_a_cookie_and_never_the_token()
    {
        var response = await SignInAsync();

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain(_token, "the token is the one thing that must not reach the browser");

        var cookie = response.Headers.GetValues("Set-Cookie").Single();

        cookie.Should().StartWith("__Host-bff=");
        cookie.Should().ContainEquivalentOf("httponly", "script must not be able to read it — the whole point");
        cookie.Should().ContainEquivalentOf("secure");
        cookie.Should().ContainEquivalentOf("samesite=strict", "nothing here expects to arrive from another site");
        cookie.Should().NotContain(_token, "the ticket is encrypted, not a wrapper around the token");
    }

    /// <summary>
    /// Login writes a session cookie that carries the tokens own expiry.
    /// </summary>
    [Fact]
    public async Task Login_writes_a_session_cookie_that_carries_the_tokens_own_expiry()
    {
        var response = await SignInAsync();

        var cookie = response.Headers.GetValues("Set-Cookie").Single();

        // No `expires` attribute, deliberately: IsPersistent is false, so the browser drops the
        // cookie when it closes. The expiry that matters is inside the encrypted ticket —
        // ExpiresUtc, taken from the JWT's own `exp` — and nothing in a Set-Cookie header can show
        // it. So the ticket is opened rather than believed: the assertion below unprotects the
        // cookie with the host's own ticket format, because deleting the one line that copies the
        // expiry changes no header and, until this test, failed nothing — the handler would fall
        // back to its fourteen-day default and the session would outlive the token by two weeks.
        cookie.Should().NotContainEquivalentOf("expires=");
        cookie.Should().NotContainEquivalentOf("max-age=");

        var ticket = Unprotect(cookie);
        var expiry = new JwtSecurityTokenHandler().ReadJwtToken(_token).ValidTo;

        ticket.Properties.ExpiresUtc.Should().Be(new DateTimeOffset(expiry),
            "the cookie dies with the token it carries (ADR 0009), and this line is the half of " +
            "that sentence the Set-Cookie header cannot prove");
    }

    /// <summary>
    /// The cookie session is never extended past the token.
    /// </summary>
    [Fact]
    public void The_cookie_session_is_never_extended_past_the_token()
    {
        var options = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);

        // ADR 0009 says the cookie dies with the token it carries, and half of that sentence had no
        // line behind it. Sliding expiration defaults to ON: the handler renews the ticket once past
        // half its window and grants a fresh full window each time, so the session outlives the JWT
        // and the user stays apparently signed in while every forwarded call comes back 401. There
        // is no refresh token to reach for — the API issues one credential, with one lifetime.
        //
        // Asserted against the configured options because the behavior is not observable from
        // outside without waiting out half a token's life, and a test that sleeps is a test nobody
        // keeps. What it pins is exactly the line that was missing.
        options.SlidingExpiration.Should().BeFalse(
            "a renewed ticket outlives the token it was cut from");
    }

    /// <summary>
    /// Login without the application header never reaches the api.
    /// </summary>
    [Fact]
    public async Task Login_without_the_application_header_never_reaches_the_api()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, LoginPath)
        {
            Content = Credentials()
        };

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.LoginApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// Login passes the apis refusal through.
    /// </summary>
    [Fact]
    public async Task Login_passes_the_apis_refusal_through()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);

        var response = await SignInAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ---------------------------------------------------------------- registering

    /// <summary>
    /// Registration is open to a visitor who has never signed in.
    /// </summary>
    /// <remarks>
    /// The defect this fact was written against: the registration page used to call
    /// <c>/api/Auth/register</c>, which the proxy's catch-all route answered with a 401 for anyone
    /// without a session — and creating an account is the one thing a visitor with a session never
    /// does. The BFF now owns the call, beside sign-in, so the proxy's anonymous family stays
    /// exactly the catalog's (ADR 0062).
    /// </remarks>
    [Fact]
    public async Task Registration_is_open_to_a_visitor_who_has_never_signed_in()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Created);

        var response = await SendAsync(HttpMethod.Post, RegisterPath, Registration());

        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var forwarded = _factory.LoginApi.Requests.Should().ContainSingle().Subject;

        forwarded.Uri!.AbsolutePath.Should().Be("/Auth/register");
        forwarded.Authorization.Should().BeNull("a visitor creating an account has no credential to send");
    }

    /// <summary>
    /// Registration passes the apis problem document through.
    /// </summary>
    /// <remarks>
    /// The opposite of sign-in's rule. A login failure's document describes a call the browser
    /// never made, so only the status is passed; a registration failure's document describes the
    /// very fields the browser submitted — a taken email, a refused password — and the form reads
    /// the per-field messages out of it.
    /// </remarks>
    [Fact]
    public async Task Registration_passes_the_apis_problem_document_through()
    {
        const string Problem =
            """{"title":"One or more validation errors occurred.","status":409,"errors":{"Email":["Email 'alice@example.com' is already taken."]}}""";

        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent(Problem, System.Text.Encoding.UTF8, "application/problem+json")
        };

        var response = await SendAsync(HttpMethod.Post, RegisterPath, Registration());

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Contain("already taken",
            "the per-field messages are what the form renders, and they exist nowhere but in this document");
    }

    /// <summary>
    /// Registration without the application header never reaches the api.
    /// </summary>
    [Fact]
    public async Task Registration_without_the_application_header_never_reaches_the_api()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, RegisterPath)
        {
            Content = Registration()
        };

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.LoginApi.Requests.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- recovering a password

    /// <summary>
    /// A forgotten password reaches the api from a visitor with no session, and answers a bare
    /// status.
    /// </summary>
    /// <remarks>
    /// Sign-in's passthrough rather than registration's: the API answers 202 with no body whether
    /// or not the address names an account (ADR 0084), so there is no document for the browser to
    /// read and none is invented.
    /// </remarks>
    [Fact]
    public async Task A_forgotten_password_reaches_the_api_and_answers_a_bare_status()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Accepted);

        var response = await ForgotPasswordAsync("grace.hopper@example.org");

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty(
            "the confirmation sentence is the page's own, the same for every address (ADR 0084)");

        var forwarded = _factory.LoginApi.Requests.Should().ContainSingle().Subject;

        forwarded.Uri!.AbsolutePath.Should().Be("/Auth/forgot-password");
        forwarded.Authorization.Should().BeNull("a visitor who forgot their password has no credential to send");
    }

    /// <summary>
    /// A reset that succeeds answers no content.
    /// </summary>
    [Fact]
    public async Task A_reset_that_succeeds_answers_no_content()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        var response = await ResetPasswordAsync();

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        _factory.LoginApi.Requests.Should().ContainSingle()
            .Which.Uri!.AbsolutePath.Should().Be("/Auth/reset-password");
    }

    /// <summary>
    /// A reset passes the apis problem document through.
    /// </summary>
    /// <remarks>
    /// Registration's rule, for registration's reason: the refusals describe the fields the
    /// browser submitted — the one generic sentence for a dead link, Identity's own words for a
    /// refused password — and the form renders the per-field messages out of the document
    /// (ADR 0084).
    /// </remarks>
    [Fact]
    public async Task A_reset_passes_the_apis_problem_document_through()
    {
        const string Problem =
            """{"title":"One or more validation errors occurred.","status":400,"errors":{"Token":["This password reset link is invalid or has expired. Request a new one and use the most recent email."]}}""";

        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(Problem, System.Text.Encoding.UTF8, "application/problem+json")
        };

        var response = await ResetPasswordAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await response.Content.ReadAsStringAsync()).Should().Contain("invalid or has expired",
            "the one generic sentence is what the form shows for every way a link can be dead");
    }

    /// <summary>
    /// Recovery without the application header never reaches the api.
    /// </summary>
    [Fact]
    public async Task Recovery_without_the_application_header_never_reaches_the_api()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, ForgotPasswordPath)
        {
            Content = JsonContent.Create(new { email = "grace.hopper@example.org" })
        };

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.LoginApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A visitors eleventh recovery request in a quarter hour is refused at this door.
    /// </summary>
    /// <remarks>
    /// The contact window's shape over the recovery pair (ADR 0084): asking costs the platform an
    /// email and — latest-only being the rule — costs the account's owner their pending link, so
    /// the window is what stands between one address and both abuses. The two endpoints share the
    /// budget, and the assertion that matters is the last one: the API was sent exactly the
    /// admitted ten.
    /// </remarks>
    [Fact]
    public async Task A_visitors_eleventh_recovery_request_in_a_quarter_hour_is_refused_at_this_door()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Accepted);

        for (var sent = 0; sent < 10; sent++)
        {
            var admitted = await ForgotPasswordAsync("grace.hopper@example.org");

            admitted.StatusCode.Should().Be(
                HttpStatusCode.Accepted, "ten requests in fifteen minutes is a person recovering");
        }

        var refused = await ForgotPasswordAsync("grace.hopper@example.org");

        refused.StatusCode.Should().Be(
            HttpStatusCode.TooManyRequests,
            "past the window the refusal is this host's own: the visitor's address is real here " +
            "and gone one hop later (ADR 0084)");
        _factory.LoginApi.Requests.Should().HaveCount(
            10, "a request refused at the door must never reach the API, and never cost an email");
    }

    // ---------------------------------------------------------------- verifying an email

    /// <summary>
    /// A verification link reaches the api from a visitor with no session, and answers a bare
    /// status.
    /// </summary>
    /// <remarks>
    /// Sign-in's passthrough rather than the reset redemption's: the API's one refusal is one
    /// fixed sentence the page renders in its own language, so no document crosses this host in
    /// either direction (ADR 0090). Anonymous, because the visitor arrives from their inbox and
    /// the session cookie is <c>SameSite=Strict</c> — even a signed-in trainer lands here bare.
    /// </remarks>
    [Fact]
    public async Task A_verification_link_reaches_the_api_and_answers_a_bare_status()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        var response = await VerifyEmailAsync();

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty();

        var forwarded = _factory.LoginApi.Requests.Should().ContainSingle().Subject;

        forwarded.Uri!.AbsolutePath.Should().Be("/Auth/verify-email");
        forwarded.Authorization.Should().BeNull(
            "the click is the proof — the visitor from the inbox has no credential to send");
    }

    /// <summary>
    /// A dead verification link answers the bare status too.
    /// </summary>
    /// <remarks>
    /// The API's problem document names a field the browser never submitted, so the BFF drops it
    /// deliberately: the page owns the one localized dead-link sentence (ADR 0090).
    /// </remarks>
    [Fact]
    public async Task A_dead_verification_link_answers_the_bare_status_too()
    {
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(
                """{"title":"One or more validation errors occurred.","status":400}""",
                System.Text.Encoding.UTF8,
                "application/problem+json")
        };

        var response = await VerifyEmailAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().BeEmpty(
            "the dead-link sentence is the page's own, in the visitor's language (ADR 0090)");
    }

    /// <summary>
    /// A verification without the application header never reaches the api.
    /// </summary>
    [Fact]
    public async Task A_verification_without_the_application_header_never_reaches_the_api()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, VerifyEmailPath)
        {
            Content = JsonContent.Create(new { token = "the-emailed-token" })
        };

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.LoginApi.Requests.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- identity

    /// <summary>
    /// User is anonymous before signing in.
    /// </summary>
    [Fact]
    public async Task User_is_anonymous_before_signing_in()
    {
        var response = await SendAsync(HttpMethod.Get, UserPath);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var user = await response.Content.ReadFromJsonAsync<BffUser>();

        user!.Claims.Should().BeEmpty("a signed-out caller is a document with no claims — never a " +
            "null one, which the framework writes as an empty body that does not parse");
    }

    /// <summary>
    /// User reports the canonical name claim after signing in.
    /// </summary>
    [Fact]
    public async Task User_reports_the_canonical_name_claim_after_signing_in()
    {
        await SignInAsync();

        var response = await SendAsync(HttpMethod.Get, UserPath);
        var user = await response.Content.ReadFromJsonAsync<BffUser>();

        user!.Claims.Should().Contain(
            claim => claim.Type == ClaimTypes.Name && claim.Value == "alice",
            "the JWT carries it as `unique_name`, and an interface asking for User.Identity.Name " +
            "would otherwise render nothing");
    }

    /// <summary>
    /// User without the application header is refused.
    /// </summary>
    /// <remarks>
    /// The group's own filter refuses it, so the refusal follows whatever address reaches the
    /// endpoint (BFF-06).
    /// </remarks>
    [Theory]
    [InlineData(UserPath)]
    [InlineData("BFF/User")]
    public async Task User_without_the_application_header_is_refused(string path)
    {
        var response = await _browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---------------------------------------------------------------- forwarding

    /// <summary>
    /// A forwarded call carries the token and drops the prefix.
    /// </summary>
    [Fact]
    public async Task A_forwarded_call_carries_the_token_and_drops_the_prefix()
    {
        await SignInAsync();

        var response = await SendAsync(HttpMethod.Get, ForwardedPath);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var forwarded = _factory.ProxiedApi.Requests.Should().ContainSingle().Subject;

        forwarded.Uri!.AbsolutePath.Should().Be("/Trainer/me");
        forwarded.Authorization.Should().Be($"Bearer {_token}",
            "the credential is attached server-side, from the cookie");
    }

    /// <summary>
    /// A forwarded call without a session never reaches the api.
    /// </summary>
    /// <remarks>
    /// The reason narrowed when the catalog became reachable: it is no longer true of every path
    /// that the API would refuse an anonymous call anyway. It is still true of this one, and of
    /// everything the catch-all route matches, which is what this fact pins (ADR 0062).
    /// </remarks>
    [Fact]
    public async Task A_forwarded_call_without_a_session_never_reaches_the_api()
    {
        var response = await SendAsync(HttpMethod.Get, ForwardedPath);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized,
            "outside the catalog an anonymous call would be forwarded without a token and " +
            "refused anyway, one hop later");
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// An account door is never forwarded, whoever asks.
    /// </summary>
    /// <remarks>
    /// This host answers these conversations itself, because it keeps the token and counts the
    /// visitor's attempts. The last addresses name nothing anybody decided to forward: a new account
    /// action waits for that decision (BFF-05, ABU-02, ABU-05).
    /// </remarks>
    [Theory]
    [InlineData("api/Auth/login")]
    [InlineData("api/auth/LOGIN/")]
    [InlineData("api/Auth/register")]
    [InlineData("api/Auth/forgot-password")]
    [InlineData("api/Auth/reset-password")]
    [InlineData("api/Auth/verify-email")]
    [InlineData("api/Auth/erase-account")]
    [InlineData("api/Auth/become-trainer")]
    [InlineData("api/Auth/something-new")]
    [InlineData("api/Auth")]
    public async Task An_account_door_is_never_forwarded(string path)
    {
        await SignInAsync();

        var response = await SendAsync(HttpMethod.Post, path, Credentials());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// An account door without a session is refused like any other path that needs one.
    /// </summary>
    [Fact]
    public async Task An_account_door_without_a_session_is_refused()
    {
        var response = await SendAsync(HttpMethod.Post, "api/Auth/login", Credentials());

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// An account action is forwarded for the method it was decided for, and no other.
    /// </summary>
    [Fact]
    public async Task An_account_action_is_not_forwarded_for_another_method()
    {
        await SignInAsync();

        var response = await SendAsync(HttpMethod.Delete, "api/Auth/me");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// The account actions the front end calls through the proxy reach the api.
    /// </summary>
    [Theory]
    [InlineData("GET", "me")]
    [InlineData("PUT", "language")]
    [InlineData("POST", "change-password")]
    [InlineData("POST", "resend-verification")]
    public async Task An_account_action_of_a_signed_in_member_is_forwarded(string method, string action)
    {
        await SignInAsync();

        var response = await SendAsync(new HttpMethod(method), $"api/Auth/{action}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var forwarded = _factory.ProxiedApi.Requests.Should().ContainSingle().Subject;

        forwarded.Method.Should().Be(new HttpMethod(method));
        forwarded.Uri!.AbsolutePath.Should().Be($"/Auth/{action}");
        forwarded.Authorization.Should().Be($"Bearer {_token}");
    }

    /// <summary>
    /// The catalog is forwarded without a session, and without a token.
    /// </summary>
    /// <remarks>
    /// The one path this proxy carries for a visitor who has never signed in. Two assertions rather
    /// than one: that it arrives at all, and that it arrives <em>bare</em> — the token transform is
    /// untouched and simply finds nothing in the cookie, so an anonymous read cannot borrow anybody
    /// else's credential (ADR 0062).
    /// </remarks>
    [Fact]
    public async Task The_catalog_is_forwarded_without_a_session_and_without_a_token()
    {
        var response = await SendAsync(HttpMethod.Get, AnonymousPath);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var forwarded = _factory.ProxiedApi.Requests.Should().ContainSingle().Subject;

        forwarded.Uri!.AbsolutePath.Should().Be("/Catalog/trainings",
            "the prefix is dropped on this route as on the other one");
        forwarded.Authorization.Should().BeNull(
            "there is no session to take a token from, and the transform adds nothing rather than failing");
    }

    /// <summary>
    /// The reviews of a public page are read without a session.
    /// </summary>
    /// <remarks>
    /// The third family the proxy forwards without a credential (ADR 0223): a visitor reads what
    /// participants think before they have an account.
    /// </remarks>
    [Theory]
    [InlineData("trainings")]
    [InlineData("trainers")]
    public async Task The_reviews_of_a_public_page_are_read_without_a_session(string subjects)
    {
        var id = Guid.NewGuid();

        var response = await SendAsync(HttpMethod.Get, $"api/Review/{subjects}/{id}?page=2&pageSize=5");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var forwarded = _factory.ProxiedApi.Requests.Should().ContainSingle().Subject;
        forwarded.Uri!.PathAndQuery.Should().Be($"/Review/{subjects}/{id}?page=2&pageSize=5");
        forwarded.Authorization.Should().BeNull("a visitor has no credential to send");
    }

    /// <summary>
    /// A visitor reports a comment without a session, the eleventh one in fifteen minutes is refused at this door, and the
    /// catalog still answers them (ADR 0222).
    /// </summary>
    [Fact]
    public async Task A_visitors_eleventh_report_of_a_comment_is_refused_at_this_door()
    {
        for (var report = 0; report < BffExtensions.CommentReportPermitsPerWindow; report++)
        {
            (await SendAsync(HttpMethod.Post, $"/api/CommentReport/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        _factory.ProxiedApi.Requests.Should().HaveCount(BffExtensions.CommentReportPermitsPerWindow).And
            .OnlyContain(forwarded => forwarded.Uri!.AbsolutePath.StartsWith("/CommentReport/", StringComparison.Ordinal)
                && forwarded.Authorization == null);

        var refused = await SendAsync(HttpMethod.Post, $"/api/CommentReport/{Guid.NewGuid()}");

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await SendAsync(HttpMethod.Get, AnonymousPath)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>
    /// The reports themselves are the administration's: a visitor who asks for them is stopped here, and so is a page of
    /// another site that posts a report in a visitor's name.
    /// </summary>
    [Fact]
    public async Task Only_the_report_of_a_comment_is_open_to_a_visitor()
    {
        (await SendAsync(HttpMethod.Get, "/api/Administration/comment-reports")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        using var fromElsewhere = new HttpRequestMessage(HttpMethod.Post, $"/api/CommentReport/{Guid.NewGuid()}");
        (await _browser.SendAsync(fromElsewhere)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// The catalog carries the token of a visitor who has one.
    /// </summary>
    /// <remarks>
    /// Anonymous means "no policy to satisfy", not "stripped". A signed-in visitor browsing the
    /// public catalog reaches the API as themselves, which is what keeps one route from behaving
    /// like two different proxies.
    /// </remarks>
    [Fact]
    public async Task The_catalog_carries_the_token_of_a_visitor_who_has_one()
    {
        await SignInAsync();

        var response = await SendAsync(HttpMethod.Get, AnonymousPath);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.ProxiedApi.Requests.Should().ContainSingle()
            .Which.Authorization.Should().Be($"Bearer {_token}");
    }

    /// <summary>
    /// A call that says nothing about where it came from is refused.
    /// </summary>
    /// <remarks>
    /// The safety argument of the anonymous route. Opening a path to anonymous callers does not
    /// open the proxy: the guard runs on the prefix, before authentication, and knows nothing about
    /// routes.
    /// <para>
    /// This request carries neither the application's header nor the browser's own account of its
    /// origin, so it proves nothing and is refused. A browser too old to send <c>Sec-Fetch-*</c>
    /// lands here: it loses images, not function (ADR 0063).
    /// </para>
    /// </remarks>
    [Fact]
    public async Task A_call_that_says_nothing_about_where_it_came_from_is_refused()
    {
        var response = await _browser.GetAsync(AnonymousPath);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// An image this application asked for reaches the API without the application header.
    /// </summary>
    /// <remarks>
    /// The defect ADR 0063 found, from the other side. An <c>&lt;img&gt;</c> cannot set a custom
    /// header — which the guard's own documentation gives as its strength, and which is equally true
    /// of <em>our</em> images. Every portrait this front end rendered was refused 403 before
    /// reaching the API, and nothing noticed because nothing renders a real page against a real BFF.
    /// <para>
    /// What replaces the header for a safe read is the browser's own account of the origin.
    /// <c>Sec-Fetch-Site</c> is set by the browser and its name is forbidden to script, so a page
    /// cannot claim <c>same-origin</c> for a request it did not make from here.
    /// </para>
    /// </remarks>
    [Fact]
    public async Task An_image_this_application_asked_for_reaches_the_api_without_the_application_header()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, AnonymousPath);

        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        request.Headers.Add("Sec-Fetch-Dest", "image");

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.ProxiedApi.Requests.Should().ContainSingle();
    }

    /// <summary>
    /// A head request this page asked for is admitted as a safe read.
    /// </summary>
    /// <remarks>
    /// The relaxation admits both safe methods, not just GET — a preload or a cache revalidation
    /// asks with HEAD and carries no application header, exactly as an image does. Asserted
    /// because the guard names the two methods one by one, and dropping HEAD would refuse those
    /// requests while every other fact here stayed green.
    /// </remarks>
    [Fact]
    public async Task A_head_request_this_page_asked_for_is_admitted_as_a_safe_read()
    {
        var request = new HttpRequestMessage(HttpMethod.Head, AnonymousPath);

        request.Headers.Add("Sec-Fetch-Site", "same-origin");

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        _factory.ProxiedApi.Requests.Should().ContainSingle();
    }

    /// <summary>
    /// A read a sibling site asked for is refused.
    /// </summary>
    /// <remarks>
    /// <c>same-site</c> is not <c>same-origin</c>: a page on a sibling subdomain earns the former
    /// and must be refused all the same, because the attestation the guard trusts is "this very
    /// origin asked" and nothing looser. The suite sent <c>same-origin</c> and <c>cross-site</c>;
    /// the value between them is the one a typo in the guard would quietly admit.
    /// </remarks>
    [Fact]
    public async Task A_read_a_sibling_site_asked_for_is_refused()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, AnonymousPath);

        request.Headers.Add("Sec-Fetch-Site", "same-site");
        request.Headers.Add("Sec-Fetch-Dest", "image");

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// An image another site asked for is refused.
    /// </summary>
    /// <remarks>
    /// The half that keeps the relaxation honest. A third-party page embedding our address gets
    /// <c>cross-site</c> from its own browser and cannot say otherwise — and its request would carry
    /// no cookie either, the session being <c>SameSite=Strict</c>.
    /// </remarks>
    [Fact]
    public async Task An_image_another_site_asked_for_is_refused()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, AnonymousPath);

        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("Sec-Fetch-Dest", "image");

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A write from this origin without the application header is still refused.
    /// </summary>
    /// <remarks>
    /// The boundary of the relaxation, and the fact that makes it defensible: it covers reads and
    /// nothing else. A write is what the guard was built for, and a same-origin attestation does not
    /// excuse one — the header stays the only thing that admits a write. Asserted with a session,
    /// so that the guard alone can be what refuses it, and at an address in either case (BFF-06).
    /// </remarks>
    [Theory]
    [InlineData(ForwardedPath)]
    [InlineData("API/Trainer/me")]
    public async Task A_write_from_this_origin_without_the_application_header_is_still_refused(string path)
    {
        await SignInAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, path);

        request.Headers.Add("Sec-Fetch-Site", "same-origin");

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A forwarded call without the application header is refused even with a session.
    /// </summary>
    /// <remarks>
    /// The guard covers every address the proxy forwards, and routing reads a path without regard
    /// to case, so the guard does too (BFF-06).
    /// </remarks>
    [Theory]
    [InlineData(ForwardedPath)]
    [InlineData("API/Trainer/me")]
    [InlineData("%61pi/Trainer/me")]
    public async Task A_forwarded_call_without_the_application_header_is_refused_even_with_a_session(string path)
    {
        await SignInAsync();

        // The forgery case exactly: the browser attaches the cookie to a request the application
        // did not make. This one says nothing at all about where it came from — no header, and no
        // Sec-Fetch-Site to speak for it — so neither way past the guard is open to it.
        var response = await _browser.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A form another site posts to a page is refused by the framework.
    /// </summary>
    /// <remarks>
    /// The other half of this host's forgery story, and the half it no longer writes itself. The
    /// pages are Razor component endpoints, and every one carries the framework's antiforgery
    /// metadata; .NET 11 inserts its cross-origin protection into every application built with
    /// <c>WebApplication.CreateBuilder</c> and judges those endpoints from the browser's
    /// <c>Sec-Fetch-Site</c> and <c>Origin</c>. A form another site submits here — the forgery
    /// case for a page — is refused before any component reads it, with no <c>UseAntiforgery</c>
    /// in the pipeline (ADR 0105).
    /// </remarks>
    [Fact]
    public async Task A_form_another_site_posts_to_a_page_is_refused_by_the_framework()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/login")
        {
            Content = new FormUrlEncodedContent([new("username", "admin"), new("password", "admin")])
        };

        request.Headers.Add("Sec-Fetch-Site", "cross-site");
        request.Headers.Add("Origin", "https://elsewhere.example");

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
            "the framework's cross-origin protection marks the request invalid and the page refuses it");
        _factory.ProxiedApi.Requests.Should().BeEmpty();
        _factory.LoginApi.Requests.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- signing out

    /// <summary>
    /// Logout ends the session rather than forgetting it.
    /// </summary>
    [Fact]
    public async Task Logout_ends_the_session_rather_than_forgetting_it()
    {
        await SignInAsync();

        var logout = await SendAsync(HttpMethod.Post, LogoutPath);

        logout.StatusCode.Should().Be(HttpStatusCode.NoContent,
            "signing out answers a cleared cookie and nothing else");

        var afterwards = await SendAsync(HttpMethod.Get, ForwardedPath);

        afterwards.StatusCode.Should().Be(HttpStatusCode.Unauthorized,
            "the credential lived on the server side of the boundary, so dropping the cookie " +
            "revokes access — clearing localStorage never did");
    }

    /// <summary>
    /// Logout clears the cookie rather than leaving it to expire.
    /// </summary>
    /// <remarks>
    /// The sibling fact asserts the session is over — a later call answers 401. This one asserts
    /// the browser is told so: sign-out's 204 must carry the <c>Set-Cookie</c> that deletes
    /// <c>__Host-bff</c>, or the browser keeps sending a dead ticket until it expires on its own.
    /// </remarks>
    [Fact]
    public async Task Logout_clears_the_cookie_rather_than_leaving_it_to_expire()
    {
        await SignInAsync();

        var logout = await SendAsync(HttpMethod.Post, LogoutPath);

        var cookie = logout.Headers.GetValues("Set-Cookie").Single();

        cookie.Should().StartWith("__Host-bff=;", "signing out empties the cookie");
        cookie.Should().ContainEquivalentOf("expires=Thu, 01 Jan 1970",
            "a deletion is an expiry in the past — anything else leaves the cookie in the jar");
    }

    /// <summary>
    /// Logout without the application header is refused.
    /// </summary>
    [Fact]
    public async Task Logout_without_the_application_header_is_refused()
    {
        await SignInAsync();

        // Not a variation on the tests above. This endpoint was reachable without the header,
        // because its signature was RequestDelegate's and route-handler filters do not run for
        // one: a cross-site POST could end the session. Asserting the 403 is what holds the
        // signature in place — nothing else here would notice it changing back.
        var response = await _browser.PostAsync(LogoutPath, content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---------------------------------------------------------------- erasing the account

    /// <summary>
    /// Erasing the account calls the api as the sessions owner.
    /// </summary>
    /// <remarks>
    /// The first of this host's own endpoints to call the API as somebody, so the wire is the
    /// assertion: the call is not forwarded — the sign-out has to happen here, on the way back —
    /// and the token has to be read from the cookie's ticket and attached by hand (ADR 0085).
    /// Dropping that line would send the password to an endpoint that answers 401, and nothing
    /// but this fact would say why.
    /// </remarks>
    [Fact]
    public async Task Erasing_the_account_calls_the_api_as_the_sessions_owner()
    {
        await SignInAsync();
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        var response = await EraseAccountAsync();

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var forwarded = _factory.LoginApi.Requests
            .Single(request => request.Uri!.AbsolutePath == "/Auth/erase-account");

        forwarded.Authorization.Should().Be($"Bearer {_token}",
            "the API decides who is erased from the token, and the token lives in the cookie's " +
            "ticket — the browser never held it to send");
        forwarded.Body.Should().Contain("Password1!",
            "the password is the proof of intent, and it must reach the endpoint that checks it");
    }

    /// <summary>
    /// Becoming a trainer calls the api as the session's owner, and moves the session onto the
    /// token the api answers (ADR 0126).
    /// </summary>
    /// <remarks>
    /// The member's token names no trainer, and the trainer surface reads nothing else, so the
    /// session must leave this exchange carrying the new one — read back here through the user
    /// endpoint, whose name claim is the new token's.
    /// </remarks>
    [Fact]
    public async Task Becoming_a_trainer_moves_the_session_onto_the_token_the_api_answers()
    {
        await SignInAsync();
        var trainersToken = BffFactory.IssueToken("alice-the-trainer");
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = JsonContent.Create(new { trainerId = Guid.NewGuid(), token = trainersToken })
        };

        var becoming = await SendAsync(HttpMethod.Post, BecomeTrainerPath, JsonContent.Create(new
        {
            firstname = "Alice",
            lastname = "Liddell",
            contactEmail = "alice@example.org"
        }));

        becoming.StatusCode.Should().Be(HttpStatusCode.NoContent);
        becoming.Content.Headers.ContentLength.Should().Be(0, "the token stays here, never in the browser");

        var forwarded = _factory.LoginApi.Requests
            .Single(request => request.Uri!.AbsolutePath == "/Auth/become-trainer");
        forwarded.Authorization.Should().Be($"Bearer {_token}", "the API decides who becomes a trainer from the token");
        forwarded.Body.Should().Contain("alice@example.org");

        var user = await (await SendAsync(HttpMethod.Get, UserPath)).Content.ReadFromJsonAsync<BffUser>();
        user!.Claims.Should().Contain(
            claim => claim.Type == ClaimTypes.Name && claim.Value == "alice-the-trainer",
            "the session now carries the token the API answered, not the member's");
    }

    /// <summary>
    /// Becoming a trainer, refused, passes the api's problem through and keeps the session as it was.
    /// </summary>
    [Fact]
    public async Task Becoming_a_trainer_refused_passes_the_apis_problem_through()
    {
        await SignInAsync();
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent(
                """{"title":"Conflict","status":409,"errors":{"":["This account already offers trainings."]}}""",
                Encoding.UTF8,
                "application/problem+json")
        };

        var becoming = await SendAsync(HttpMethod.Post, BecomeTrainerPath, JsonContent.Create(new
        {
            firstname = "Alice",
            lastname = "Liddell",
            contactEmail = "alice@example.org"
        }));

        becoming.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await becoming.Content.ReadAsStringAsync()).Should().Contain("already offers trainings");
        var user = await (await SendAsync(HttpMethod.Get, UserPath)).Content.ReadFromJsonAsync<BffUser>();
        user!.Claims.Should().Contain(claim => claim.Type == ClaimTypes.Name && claim.Value == "alice");
    }

    /// <summary>
    /// An erased account leaves no session behind.
    /// </summary>
    /// <remarks>
    /// Sign-out's pair of facts, folded into the flow that makes them mandatory: a cookie session
    /// over an erased account would be a session about nothing, so the 204 must carry the
    /// deletion header and the next forwarded call must meet a closed door (ADR 0085).
    /// </remarks>
    [Fact]
    public async Task An_erased_account_leaves_no_session_behind()
    {
        await SignInAsync();
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NoContent);

        var erased = await EraseAccountAsync();

        var cookie = erased.Headers.GetValues("Set-Cookie").Single();

        cookie.Should().StartWith("__Host-bff=;", "the answer that erases the account empties the cookie");
        cookie.Should().ContainEquivalentOf("expires=Thu, 01 Jan 1970",
            "a deletion is an expiry in the past — anything else leaves a dead ticket in the jar");

        var afterwards = await SendAsync(HttpMethod.Get, ForwardedPath);

        afterwards.StatusCode.Should().Be(HttpStatusCode.Unauthorized,
            "the account is gone, and the session that asked must be gone with it");
    }

    /// <summary>
    /// An erasure the api refuses passes through and keeps the session.
    /// </summary>
    /// <remarks>
    /// Registration's passthrough, for registration's reason: the refusal describes the very
    /// field the browser submitted — the wrong password, keyed to <c>Password</c> — and the
    /// dialog reads the message out of the document. And a refused erasure must change nothing:
    /// the session survives, because nothing was erased (ADR 0085).
    /// </remarks>
    [Fact]
    public async Task An_erasure_the_api_refuses_passes_through_and_keeps_the_session()
    {
        const string Problem =
            """{"title":"One or more validation errors occurred.","status":400,"errors":{"Password":["The password is incorrect."]}}""";

        await SignInAsync();
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(Problem, System.Text.Encoding.UTF8, "application/problem+json")
        };

        var refused = await EraseAccountAsync();

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        refused.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await refused.Content.ReadAsStringAsync()).Should().Contain("The password is incorrect.",
            "the per-field message is what the dialog renders, and it exists nowhere but in this document");

        var afterwards = await SendAsync(HttpMethod.Get, ForwardedPath);

        afterwards.StatusCode.Should().Be(HttpStatusCode.OK,
            "a refused erasure erased nothing, so the session it arrived on keeps working");
    }

    /// <summary>
    /// Erasing without a session is refused before the api hears of it.
    /// </summary>
    [Fact]
    public async Task Erasing_without_a_session_is_refused_before_the_api_hears_of_it()
    {
        var response = await EraseAccountAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized,
            "there is no account to erase without a session naming one");
        _factory.LoginApi.Requests.Should().BeEmpty(
            "an anonymous erasure must never reach the API, password and all");
    }

    /// <summary>
    /// Erasing without the application header is refused.
    /// </summary>
    /// <remarks>
    /// The forgery case, on the one endpoint where it would cost the most: the browser attaches
    /// the cookie to a request the application did not make, and the guard's header is what
    /// refuses it — a cross-site POST must not be able to destroy an account.
    /// </remarks>
    [Fact]
    public async Task Erasing_without_the_application_header_is_refused()
    {
        await SignInAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, EraseAccountPath)
        {
            Content = JsonContent.Create(new { password = "Password1!" })
        };

        var response = await _browser.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.LoginApi.Requests.Should().ContainSingle(
            "sign-in's own call is the only one the API heard — the forged erasure never left this host");
    }

    // ---------------------------------------------------------------- the host's own wiring

    /// <summary>
    /// The bff refuses a configuration without the apis address.
    /// </summary>
    /// <remarks>
    /// The guard in <c>AddBff</c> exists so a missing address fails at startup, loudly, instead of
    /// as an obscure connection error on the first sign-in. Asserted against the extension
    /// directly rather than a rebuilt host: the factory's configuration hooks run before the
    /// application's own files load, so a host-level override cannot make the value disappear —
    /// and the guard is a line of <c>AddBff</c>, not of the host around it.
    /// </remarks>
    [Fact]
    public void The_bff_refuses_a_configuration_without_the_apis_address()
    {
        var registering = () => new ServiceCollection().AddBff(new ConfigurationBuilder().Build());

        registering.Should().Throw<InvalidOperationException>()
            .WithMessage("*Api:BaseAddress*",
                "the BFF forwards to the API and has no sensible default — a localhost address in " +
                "production would fail obscurely, and silently");
    }

    /// <summary>
    /// An authorization denial answers 403 rather than a redirect.
    /// </summary>
    /// <remarks>
    /// The caller is a fetch client, so the cookie handler's two redirects are rewritten as status
    /// codes. The 401 half is exercised by every fact that calls without a session; the 403 half —
    /// <c>OnRedirectToAccessDenied</c> — had no path through the production routes, so this fact
    /// drives the handler's forbid directly and asserts the rewrite, not a 302 to a page that does
    /// not exist server-side.
    /// </remarks>
    [Fact]
    public async Task An_authorization_denial_answers_403_rather_than_a_redirect()
    {
        using var probed = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
                services.AddSingleton<IStartupFilter>(new ForbidProbe())));
        using var browser = probed.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

        var response = await browser.GetAsync(ForbidProbe.Path);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden,
            "a denial is a status code here, never a redirect to an AccessDenied page");
        response.Headers.Location.Should().BeNull();
    }

    /// <summary>
    /// Prepends one probe endpoint that asks the cookie handler to forbid, so the rewrite of the
    /// AccessDenied redirect is observable without inventing a production route that denies.
    /// </summary>
    private sealed class ForbidProbe : IStartupFilter
    {
        public const string Path = "/forbid-probe";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    if (context.Request.Path == Path)
                    {
                        await context.ForbidAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        return;
                    }

                    await nextMiddleware(context);
                });
                next(app);
            };
    }

    // ---------------------------------------------------------------- helpers

    private static HttpContent Credentials() =>
        JsonContent.Create(new { username = "alice", password = "Password1!" });

    private static HttpContent Registration() =>
        JsonContent.Create(new
        {
            username = "alice",
            email = "alice@example.com",
            password = "Password1!",
            confirmPassword = "Password1!",
            firstname = "Alice",
            lastname = "Martin"
        });

    /// <summary>
    /// A contact message with a genuine token reaches the API, and never through the proxy.
    /// </summary>
    /// <remarks>
    /// The whole shape of ADR 0083 in one fact. The token is judged first — the siteverify call
    /// carries the secret and the token, which is the one place the secret may travel — and only
    /// then is the message forwarded, over the BFF's own client. The proxy staying silent is the
    /// load-bearing half: the endpoint stands at the very address the proxy used to serve, so a
    /// proxied twin would be a door around the judgment, and this fact is what notices one coming
    /// back.
    /// </remarks>
    [Fact]
    public async Task A_contact_message_with_a_genuine_token_reaches_the_api_and_never_the_proxy()
    {
        _factory.TurnstileApi.Respond = _ => RecordingHandler.Ok("""{"success":true}""");
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Accepted);
        var trainerId = Guid.NewGuid();

        var accepted = await ContactAsync(trainerId, "a-token-the-widget-minted");

        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);

        var judged = _factory.TurnstileApi.Requests.Should().ContainSingle().Subject;
        judged.Uri!.AbsolutePath.Should().Be("/turnstile/v0/siteverify");
        judged.Body.Should().Contain(BffFactory.TurnstileSecretKey,
            "the secret is how this host proves itself to Cloudflare, and this call is the one " +
            "place it may travel");
        judged.Body.Should().Contain("a-token-the-widget-minted");

        var forwarded = _factory.LoginApi.Requests.Should().ContainSingle().Subject;
        forwarded.Uri!.AbsolutePath.Should().Be($"/Catalog/trainers/{trainerId}/contact");
        forwarded.Body.Should().NotContain("a-token-the-widget-minted",
            "the API never learns a challenge existed: what is forwarded is exactly the " +
            "contract it publishes");

        _factory.ProxiedApi.Requests.Should().BeEmpty(
            "the proxy forwards no contact path: the endpoint is the only door (ADR 0083)");
    }

    /// <summary>
    /// A token cloudflare refuses is answered 403 and the message is never forwarded.
    /// </summary>
    [Fact]
    public async Task A_token_cloudflare_refuses_is_answered_403_and_the_message_is_never_forwarded()
    {
        _factory.TurnstileApi.Respond = _ => RecordingHandler.Ok("""{"success":false}""");

        var refused = await ContactAsync(Guid.NewGuid(), "a-token-somebody-already-spent");

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.LoginApi.Requests.Should().BeEmpty(
            "a message whose sender could not be vouched for is refused before any work is done " +
            "on it");
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A contact message with no token is refused without asking cloudflare anything.
    /// </summary>
    [Fact]
    public async Task A_contact_message_with_no_token_is_refused_without_asking_cloudflare()
    {
        var refused = await ContactAsync(Guid.NewGuid(), token: null);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.TurnstileApi.Requests.Should().BeEmpty(
            "an absent token needs no verdict: there is nothing to verify");
        _factory.LoginApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A contact message without the application header is refused before anything is asked.
    /// </summary>
    /// <remarks>
    /// The contact endpoint stands outside the <c>/bff</c> group, so the guard on the <c>/api</c>
    /// prefix is what refuses the message (BFF-06). It carries a token Cloudflare would accept, so
    /// that nothing but the missing header can explain the refusal.
    /// </remarks>
    [Theory]
    [InlineData("api/Catalog/trainers")]
    [InlineData("API/Catalog/trainers")]
    public async Task A_contact_message_without_the_application_header_is_refused(string trainersPath)
    {
        _factory.TurnstileApi.Respond = _ => RecordingHandler.Ok("""{"success":true}""");
        var request = new HttpRequestMessage(HttpMethod.Post, $"{trainersPath}/{Guid.NewGuid()}/contact")
        {
            Content = JsonContent.Create(new { message = "I would like to book this training." })
        };
        request.Headers.Add(BffContract.TurnstileTokenHeader, "a-genuine-token");

        var refused = await _browser.SendAsync(request);

        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        _factory.TurnstileApi.Requests.Should().BeEmpty("the guard refuses before any work is done");
        _factory.LoginApi.Requests.Should().BeEmpty();
        _factory.ProxiedApi.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// The apis own verdict passes through the contact endpoint, body and status alike.
    /// </summary>
    /// <remarks>
    /// The form reads the per-field messages out of the problem document the way registration's
    /// does, so the endpoint must hand the document over rather than summarize it.
    /// </remarks>
    [Fact]
    public async Task The_apis_own_verdict_passes_through_the_contact_endpoint()
    {
        _factory.TurnstileApi.Respond = _ => RecordingHandler.Ok("""{"success":true}""");
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(
                """{"title":"Not Found","status":404}""",
                System.Text.Encoding.UTF8,
                "application/problem+json")
        };

        var answered = await ContactAsync(Guid.NewGuid(), "a-genuine-token");

        answered.StatusCode.Should().Be(HttpStatusCode.NotFound);
        answered.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await answered.Content.ReadAsStringAsync()).Should().Contain("Not Found");
    }

    /// <summary>
    /// The turnstile site key is served to the front end and the secret never is.
    /// </summary>
    /// <remarks>
    /// The WebAssembly application carries no configuration of its own (ADR 0035), so this
    /// endpoint is the one channel the widget's public key reaches a browser through — and the
    /// pair's other half must not ride along, because everything this endpoint answers ends up in
    /// the page.
    /// </remarks>
    [Fact]
    public async Task The_turnstile_site_key_is_served_to_the_front_end_and_the_secret_never_is()
    {
        var answered = await SendAsync(HttpMethod.Get, "bff/turnstile");

        answered.StatusCode.Should().Be(HttpStatusCode.OK);

        var body = await answered.Content.ReadAsStringAsync();

        body.Should().Contain(BffFactory.TurnstileSiteKey);
        body.Should().NotContain(BffFactory.TurnstileSecretKey,
            "the secret's one place to travel is the siteverify call, never a browser");
    }

    /// <summary>
    /// With no key pair a contact message is forwarded without a token being asked for.
    /// </summary>
    /// <remarks>
    /// The off state ADR 0083 decided: an operator who configured neither key chose to run
    /// without the challenge, and the message travels as it did before the challenge existed —
    /// with the honeypot and both windows still standing. Cloudflare staying silent is the half
    /// worth asserting, because a verifier consulted with no secret would refuse everything and
    /// quietly close the form for every visitor.
    /// </remarks>
    [Fact]
    public async Task With_no_key_pair_a_contact_message_is_forwarded_without_a_token()
    {
        using var unconfigured = new BffFactory(turnstileSiteKey: null, turnstileSecretKey: null);
        using var browser = unconfigured.CreateBrowser();
        unconfigured.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Accepted);
        var trainerId = Guid.NewGuid();

        var accepted = await ContactAsync(trainerId, token: null, browser);

        accepted.StatusCode.Should().Be(HttpStatusCode.Accepted);
        unconfigured.TurnstileApi.Requests.Should().BeEmpty(
            "with no pair there is no judgment to ask for");
        unconfigured.LoginApi.Requests.Should().ContainSingle()
            .Which.Uri!.AbsolutePath.Should().Be($"/Catalog/trainers/{trainerId}/contact");
        unconfigured.ProxiedApi.Requests.Should().BeEmpty(
            "the endpoint is the only door whether or not the challenge is on (ADR 0083)");
    }

    /// <summary>
    /// With no key pair the turnstile endpoint answers no site key.
    /// </summary>
    /// <remarks>
    /// The dialog reads a null key as "no challenge to render" — there is always a document, and
    /// it always parses, so the browser never has to treat an off state as an error.
    /// </remarks>
    [Fact]
    public async Task With_no_key_pair_the_turnstile_endpoint_answers_no_site_key()
    {
        using var unconfigured = new BffFactory(turnstileSiteKey: null, turnstileSecretKey: null);
        using var browser = unconfigured.CreateBrowser();

        var request = new HttpRequestMessage(HttpMethod.Get, "bff/turnstile");
        request.Headers.Add(BffContract.RequestedWithHeader, BffContract.RequestedWithValue);

        var answered = await browser.SendAsync(request);

        answered.StatusCode.Should().Be(HttpStatusCode.OK);

        var settings = await answered.Content.ReadFromJsonAsync<TurnstileSettings>();

        settings!.SiteKey.Should().BeNull();
    }

    /// <summary>
    /// Half a key pair refuses to start.
    /// </summary>
    /// <remarks>
    /// One key without the other is not a smaller configuration but a broken one: a site key with
    /// no secret would render a widget whose every token is then refused, and a secret with no
    /// site key would judge tokens no widget can mint. Startup is where that surfaces, not the
    /// first visitor (ADR 0033, ADR 0083).
    /// </remarks>
    [Fact]
    public void Half_a_key_pair_refuses_to_start()
    {
        using var half = new BffFactory(turnstileSecretKey: null);

        FluentActions.Invoking(half.CreateBrowser)
            .Should().Throw<Exception>()
            .Which.ToString().Should().Contain("travel as a pair or not at all");
    }

    /// <summary>
    /// A visitors sixth contact in a minute is refused at this door.
    /// </summary>
    /// <remarks>
    /// The sender-side half of the contact form's anti-abuse pair, and the only place it can live:
    /// this host sees the visitor's own address, where the API sees every caller wearing the
    /// proxy's (ADR 0082). The refusal must happen here to mean anything, so the last assertion is
    /// the one that matters — the API was sent exactly the admitted five, and never the sixth.
    /// </remarks>
    [Fact]
    public async Task A_visitors_sixth_contact_in_a_minute_is_refused_at_this_door()
    {
        _factory.TurnstileApi.Respond = _ => RecordingHandler.Ok("""{"success":true}""");
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Accepted);
        var trainerId = Guid.NewGuid();

        for (var sent = 0; sent < 5; sent++)
        {
            var admitted = await ContactAsync(trainerId, "a-genuine-token");

            admitted.StatusCode.Should().Be(
                HttpStatusCode.Accepted, "five messages a minute is a person writing");
        }

        var refused = await ContactAsync(trainerId, "a-genuine-token");

        refused.StatusCode.Should().Be(
            HttpStatusCode.TooManyRequests,
            "past the window the refusal is this host's own: the visitor's address is real here " +
            "and gone one hop later (ADR 0082)");
        _factory.LoginApi.Requests.Should().HaveCount(
            5, "a message refused at the door must never reach the API");
        _factory.TurnstileApi.Requests.Should().HaveCount(
            5, "the window closes before the endpoint runs, so the refused sixth costs no " +
               "verification either");
    }

    /// <summary>
    /// A visitor's eleventh sign-in in fifteen minutes is refused at this door, and never reaches
    /// the API: the lockout bounds the guesses at one account, this window how many accounts one
    /// visitor can try (ADR 0156).
    /// </summary>
    [Fact]
    public async Task A_visitors_eleventh_sign_in_is_refused_at_this_door()
    {
        for (var attempt = 0; attempt < BffExtensions.AccountPermitsPerWindow; attempt++)
        {
            (await SignInAsync()).StatusCode.Should().NotBe(
                HttpStatusCode.TooManyRequests, "ten attempts in fifteen minutes is a person mistyping");
        }

        var refused = await SignInAsync();

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        _factory.LoginApi.Requests.Should().HaveCount(
            BffExtensions.AccountPermitsPerWindow, "a sign-in refused at the door must never reach the API");
    }

    /// <summary>
    /// The account doors share one window: a visitor who spent it signing in cannot go on trying
    /// verification links (ADR 0156).
    /// </summary>
    [Fact]
    public async Task A_verification_link_is_counted_in_the_same_window_as_sign_in()
    {
        for (var attempt = 0; attempt < BffExtensions.AccountPermitsPerWindow; attempt++)
        {
            await SignInAsync();
        }

        var refused = await VerifyEmailAsync();

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        _factory.LoginApi.Requests.Should().NotContain(
            request => request.Uri!.AbsolutePath == "/Auth/verify-email",
            "a redemption refused at the door must never reach the API");
    }

    /// <summary>
    /// The catalogs reads never pay the contact windows toll.
    /// </summary>
    /// <remarks>
    /// The window is the contact endpoint's, not the family's: exhausting it with writes must
    /// leave the reads answering, or a burst of messages could take the whole catalog offline for
    /// everyone behind one address.
    /// </remarks>
    [Fact]
    public async Task The_catalogs_reads_never_pay_the_contact_windows_toll()
    {
        _factory.TurnstileApi.Respond = _ => RecordingHandler.Ok("""{"success":true}""");
        _factory.ProxiedApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Accepted);
        var trainerId = Guid.NewGuid();

        for (var sent = 0; sent < 6; sent++)
        {
            await ContactAsync(trainerId, "a-genuine-token");
        }

        var read = await SendAsync(HttpMethod.Get, AnonymousPath);

        read.StatusCode.Should().Be(
            HttpStatusCode.Accepted,
            "the stub answers 202 to whatever reaches it, and reaching it is the assertion: the " +
            "window bounds the one write, never the reads beside it");
    }

    // ---------------------------------------------------------------- the language

    /// <summary>
    /// The page answers in the language the browser asks for.
    /// </summary>
    /// <remarks>
    /// The no-flash requirement of ADR 0088, observed from outside: the prerendered response
    /// already carries the resolved language — the document's own attribute and a localized word
    /// of the layout — so the first paint is in the visitor's language, and the WebAssembly boot
    /// applies the same resolution rather than making a second one (the fact below). Nothing here
    /// waits for a script.
    /// </remarks>
    [Fact]
    public async Task The_page_answers_in_the_language_the_browser_asks_for()
    {
        var response = await GetInLanguageAsync("/catalog", "fr");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var html = await response.Content.ReadAsStringAsync();

        html.Should().Contain("lang=\"fr\"",
            "the document says the language the middleware resolved (ADR 0088)");
        html.Should().Contain("aria-label=\"Langue\"",
            "the layout's words come from the French satellite on the prerendered pass — the " +
            "proof the first paint needs no correction");
    }

    /// <summary>
    /// The page hands its language to the WebAssembly boot.
    /// </summary>
    /// <remarks>
    /// ADR 0100, observed from outside: the culture the middleware resolved travels in the page's
    /// persisted component state, which the WebAssembly host applies before it renders anything —
    /// the only channel the client has, now that it resolves nothing itself. Asked of a catalog
    /// route, which prerenders, and of the sign-in page, which does not: the boot happens on both,
    /// and so must the handoff. The cookie case is the one where the browser's own language would
    /// otherwise win, which is the disagreement the handoff exists to prevent.
    /// </remarks>
    [Theory]
    [InlineData("/catalog", "fr", null, "fr")]
    [InlineData("/login", "fr", null, "fr")]
    [InlineData("/login", "de", null, "en")]
    [InlineData("/login", "fr", "ru", "ru")]
    public async Task The_page_hands_its_language_to_the_webassembly_boot(
        string path, string acceptLanguage, string? chosen, string expected)
    {
        if (chosen is not null)
        {
            (await SendAsync(HttpMethod.Post, CulturePath, JsonContent.Create(new { language = chosen })))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        var html = await (await GetInLanguageAsync(path, acceptLanguage)).Content.ReadAsStringAsync();

        PersistedWebAssemblyState(html)
            .Count(value => value == $"\"{expected}\"")
            .Should().Be(2,
                $"the formatting culture and the language both travel to the boot as '{expected}', " +
                "the server's resolution, so the first interactive frame speaks the language of " +
                "the first painted one (ADR 0100)");
    }

    /// <summary>
    /// A regional french browser gets french.
    /// </summary>
    /// <remarks>
    /// The neutral-culture decision of ADR 0088, exercised on the browser a Belgian visitor
    /// actually has: <c>fr-BE</c> is nothing the supported list names, and the framework's parent
    /// fallback lands it on <c>fr</c> rather than on the English default.
    /// </remarks>
    [Fact]
    public async Task A_regional_french_browser_gets_french()
    {
        var html = await (await GetInLanguageAsync("/catalog", "fr-BE")).Content.ReadAsStringAsync();

        html.Should().Contain("lang=\"fr\"",
            "fr-BE falls back to its parent culture, which the list offers (ADR 0088)");
        html.Should().Contain("aria-label=\"Langue\"");
    }

    /// <summary>
    /// A language nobody offers falls back to english.
    /// </summary>
    [Fact]
    public async Task A_language_nobody_offers_falls_back_to_english()
    {
        var html = await (await GetInLanguageAsync("/catalog", "de")).Content.ReadAsStringAsync();

        html.Should().Contain("lang=\"en\"",
            "the default is explicit: English, the language of the repository (ADR 0088)");
        html.Should().Contain("Catalog");
    }

    /// <summary>
    /// The cookie choice wins over the browsers header.
    /// </summary>
    [Fact]
    public async Task The_cookie_choice_wins_over_the_browsers_header()
    {
        var chosen = await SendAsync(
            HttpMethod.Post, CulturePath, JsonContent.Create(new { language = "ru" }));

        chosen.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var html = await (await GetInLanguageAsync("/catalog", "fr")).Content.ReadAsStringAsync();

        html.Should().Contain("lang=\"ru\"",
            "an explicit choice outranks whatever the browser happens to send (ADR 0088)");
        // Decoded before asserting, because the renderer writes non-Latin text as character
        // references — the browser's half of the exchange is undoing that.
        WebUtility.HtmlDecode(html).Should().Contain("Каталог");
    }

    /// <summary>
    /// The choice is a cookie a year long, and script cannot read it.
    /// </summary>
    [Fact]
    public async Task The_choice_is_a_cookie_a_year_long_and_script_cannot_read_it()
    {
        var response = await SendAsync(
            HttpMethod.Post, CulturePath, JsonContent.Create(new { language = "fr" }));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var cookie = response.Headers.GetValues("Set-Cookie").Single();

        cookie.Should().StartWith(".AspNetCore.Culture=",
            "the standard culture cookie is the persistence — the server must know the language " +
            "before the first byte of a prerendered page (ADR 0088)");
        cookie.Should().Contain("c%3Dfr%7Cuic%3Dfr",
            "formatting culture and language travel together, one value for both");
        cookie.Should().ContainEquivalentOf("max-age=31536000", "a preference outlives the session");
        cookie.Should().ContainEquivalentOf("httponly", "nothing in the browser reads the cookie — " +
            "the boot applies the culture the page persisted instead (ADR 0100)");
        cookie.Should().ContainEquivalentOf("secure");
        cookie.Should().ContainEquivalentOf("samesite=lax",
            "unlike the session's Strict, the preference must arrive on a navigation from " +
            "elsewhere, or the first paint after following a link would be in the wrong language");
    }

    /// <summary>
    /// A signed in visitor records the choice on their account too.
    /// </summary>
    /// <remarks>
    /// The half ADR 0091 adds to ADR 0088's cookie: the browser reads in the language it just
    /// chose, and so does the mailbox. Two things are worth pinning — that the API is told at all,
    /// and that it is told with the session's own bearer, because the endpoint behind it is
    /// authorized and a call without one would silently record nothing.
    /// </remarks>
    [Fact]
    public async Task A_signed_in_visitor_records_the_choice_on_their_account_too()
    {
        await SignInAsync();

        var chosen = await SendAsync(
            HttpMethod.Post, CulturePath, JsonContent.Create(new { language = "ru" }));

        chosen.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var recorded = _factory.LoginApi.Requests
            .Should().ContainSingle(request => request.Uri!.AbsolutePath == "/Auth/language").Subject;

        recorded.Method.Should().Be(HttpMethod.Put, "an account holds one preference, so the write is idempotent");
        recorded.Authorization.Should().Be($"Bearer {_token}");
        recorded.Body.Should().Contain("\"language\":\"ru\"");
    }

    /// <summary>
    /// A choice the api refuses to record leaves the cookie as it was.
    /// </summary>
    /// <remarks>
    /// The page and the mailbox change together or not at all (ADR 0091): reporting success over a
    /// refused recording would leave an account written to in a language its owner believes changed.
    /// </remarks>
    [Fact]
    public async Task A_choice_the_api_refuses_to_record_leaves_the_cookie_as_it_was()
    {
        await SignInAsync();
        _factory.LoginApi.Respond = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);

        var chosen = await SendAsync(
            HttpMethod.Post, CulturePath, JsonContent.Create(new { language = "fr" }));

        chosen.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        chosen.Headers.Contains("Set-Cookie").Should().BeFalse("nothing was recorded, so nothing changes");
    }

    /// <summary>
    /// A visitor with no session changes the cookie and tells the api nothing.
    /// </summary>
    /// <remarks>
    /// There is no account to record a preference on, and the language selector is anonymous on
    /// purpose — choosing a language is something a visitor does before anything else (ADR 0088).
    /// </remarks>
    [Fact]
    public async Task A_visitor_with_no_session_changes_the_cookie_and_tells_the_api_nothing()
    {
        var chosen = await SendAsync(
            HttpMethod.Post, CulturePath, JsonContent.Create(new { language = "fr" }));

        chosen.StatusCode.Should().Be(HttpStatusCode.NoContent);
        chosen.Headers.GetValues("Set-Cookie").Should().ContainSingle();

        _factory.LoginApi.Requests.Should().NotContain(
            request => request.Uri!.AbsolutePath == "/Auth/language");
    }

    /// <summary>
    /// A language the list does not offer is refused.
    /// </summary>
    [Fact]
    public async Task A_language_the_list_does_not_offer_is_refused()
    {
        var response = await SendAsync(
            HttpMethod.Post, CulturePath, JsonContent.Create(new { language = "de" }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Headers.Contains("Set-Cookie").Should().BeFalse(
            "a refused choice must not leave a cookie the middleware would then ignore");
    }

    /// <summary>
    /// The choice reaches the api as accept language.
    /// </summary>
    /// <remarks>
    /// The API resolves from <c>Accept-Language</c> alone, so the proxy restates the culture this
    /// host resolved — cookie first — in that header. Without the rewrite, a visitor who chose
    /// Russian over a French browser would read Russian pages around French error sentences: the
    /// three legs disagreeing is the exact defect ADR 0088 exists to prevent.
    /// </remarks>
    [Fact]
    public async Task The_choice_reaches_the_api_as_accept_language()
    {
        await SendAsync(HttpMethod.Post, CulturePath, JsonContent.Create(new { language = "ru" }));

        var request = new HttpRequestMessage(HttpMethod.Get, AnonymousPath);
        request.Headers.Add(BffContract.RequestedWithHeader, BffContract.RequestedWithValue);
        request.Headers.Add("Accept-Language", "fr");

        await _browser.SendAsync(request);

        _factory.ProxiedApi.Requests.Single().AcceptLanguage.Should().Be("ru",
            "the proxied request says what this host resolved, not what the browser sent (ADR 0088)");
    }

    /// <summary>
    /// The bffs own call to the api speaks the resolved language.
    /// </summary>
    /// <remarks>
    /// The other channel to the API — the named client the BFF endpoints and the prerendering
    /// read clients go through — carries the same sentence, through the culture handler rather
    /// than the proxy's transform.
    /// </remarks>
    [Fact]
    public async Task The_bffs_own_call_to_the_api_speaks_the_resolved_language()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, ForgotPasswordPath)
        {
            Content = JsonContent.Create(new { email = "grace@example.org" })
        };
        request.Headers.Add(BffContract.RequestedWithHeader, BffContract.RequestedWithValue);
        request.Headers.Add("Accept-Language", "fr");

        await _browser.SendAsync(request);

        _factory.LoginApi.Requests.Single().AcceptLanguage.Should().Be("fr",
            "the culture handler restates the resolution on every call this host makes itself (ADR 0088)");
    }

    /// <summary>Fetches a page the way a browser with this language preference does.</summary>
    /// <summary>
    /// The values a page persisted for its WebAssembly components, each decoded to its JSON.
    /// </summary>
    /// <remarks>
    /// The framework writes the state as one base64 comment holding a JSON object whose values are
    /// themselves base64-encoded JSON, keyed by hashes nobody should depend on — so the values are
    /// what a fact reads, never the keys.
    /// </remarks>
    private static IReadOnlyList<string> PersistedWebAssemblyState(string html)
    {
        const string Marker = "<!--Blazor-WebAssembly-Component-State:";

        var start = html.IndexOf(Marker, StringComparison.Ordinal);

        start.Should().BeGreaterThanOrEqualTo(0, "every page that boots WebAssembly persists its state");

        var payload = html[(start + Marker.Length)..html.IndexOf("-->", start, StringComparison.Ordinal)];
        var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(Convert.FromBase64String(payload))!;

        return [.. entries.Values.Select(value => Encoding.UTF8.GetString(Convert.FromBase64String(value)))];
    }

    private async Task<HttpResponseMessage> GetInLanguageAsync(string path, string acceptLanguage)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);

        request.Headers.Add("Accept-Language", acceptLanguage);

        return await _browser.SendAsync(request);
    }

    /// <summary>The ticket inside the session cookie, opened with the host's own format.</summary>
    private AuthenticationTicket Unprotect(string setCookie)
    {
        const string Name = "__Host-bff=";
        var value = setCookie[Name.Length..setCookie.IndexOf(';', StringComparison.Ordinal)];

        return _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme)
            .TicketDataFormat
            .Unprotect(value)!;
    }

    private Task<HttpResponseMessage> SignInAsync() =>
        SendAsync(HttpMethod.Post, LoginPath, Credentials());

    /// <summary>Erases the account the way the front end does: the session's own password.</summary>
    private Task<HttpResponseMessage> EraseAccountAsync() =>
        SendAsync(HttpMethod.Post, EraseAccountPath, JsonContent.Create(new { password = "Password1!" }));

    /// <summary>Asks for a reset link the way the front end does.</summary>
    private Task<HttpResponseMessage> ForgotPasswordAsync(string email) =>
        SendAsync(HttpMethod.Post, ForgotPasswordPath, JsonContent.Create(new { email }));

    /// <summary>Redeems a reset link the way the front end does.</summary>
    private Task<HttpResponseMessage> ResetPasswordAsync() =>
        SendAsync(HttpMethod.Post, ResetPasswordPath, JsonContent.Create(new
        {
            email = "grace.hopper@example.org",
            token = "the-emailed-token",
            password = "a-new-password",
            confirmPassword = "a-new-password"
        }));

    /// <summary>Redeems a verification link the way the front end does.</summary>
    private Task<HttpResponseMessage> VerifyEmailAsync() =>
        SendAsync(HttpMethod.Post, VerifyEmailPath, JsonContent.Create(new { token = "the-emailed-token" }));

    /// <summary>Sends what the front end sends: the marker header, always.</summary>
    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = content };

        request.Headers.Add(BffContract.RequestedWithHeader, BffContract.RequestedWithValue);

        return _browser.SendAsync(request);
    }

    /// <summary>Sends a contact message the way the front end does: forgery header always, the
    /// Turnstile token when the widget minted one. A fact about another host — the unconfigured
    /// one, mostly — hands in that host's own browser.</summary>
    private Task<HttpResponseMessage> ContactAsync(Guid trainerId, string? token, HttpClient? browser = null)
    {
        var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"api/Catalog/trainers/{trainerId}/contact")
        {
            Content = JsonContent.Create(new
            {
                senderFirstname = "Grace",
                senderLastname = "Hopper",
                senderEmailAddress = "grace@example.org",
                message = "I would like to book this training."
            })
        };

        request.Headers.Add(BffContract.RequestedWithHeader, BffContract.RequestedWithValue);

        if (token is not null)
        {
            request.Headers.Add(BffContract.TurnstileTokenHeader, token);
        }

        return (browser ?? _browser).SendAsync(request);
    }
}
