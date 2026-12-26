using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using AwesomeAssertions;
using TrainingHub.Blazor.Client.Authorization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Moq;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Layout;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Layout;

/// <summary>
/// Behavior covered for the application's frame: which doors show for whom, and how the corner
/// names its caller.
/// </summary>
/// <remarks>
/// The layout is the one component every page renders inside. The signed-in doors moved from a
/// row of buttons into the user menu (ADR 0074), so the facts about them open the menu first —
/// its content is not in the document until it is. The assertions read the anchors rather than
/// the words, because "TrainingHub" contains "Training" and a markup search would pass against
/// the brand alone.
/// </remarks>
public sealed class MainLayoutTests : ComponentTest
{
    /// <summary>
    /// Main layout tests.
    /// </summary>
    public MainLayoutTests()
    {
        Services.AddSingleton(Mock.Of<IBffSessionClient>());
        Services.AddSingleton(Mock.Of<IAuthenticationStateNotifier>());
    }

    /// <summary>
    /// Rendered signed out, offers the catalog and a sign-in, and none of the trainer's space.
    /// </summary>
    /// <remarks>
    /// The catalog's link sits outside the <c>AuthorizeView</c> on purpose: it is the one screen
    /// that does not ask who is looking, so it is offered whether or not anybody is signed in
    /// (ADR 0062).
    /// </remarks>
    [Fact]
    public void RenderedSignedOut_OffersTheCatalogAndASignIn_AndNoneOfTheTrainersSpace()
    {
        // Arrange
        this.AddAuthorization().SetNotAuthorized();

        // Act
        var layout = Render<MainLayout>();

        // Assert
        Links(layout).Should().Contain("/catalog").And.Contain("/login");
        Links(layout).Should().NotContain("/calendar").And.NotContain("/participants").And.NotContain("/trainings").And.NotContain("/profile",
            "the trainer's space is behind the cookie, and its doors should not show to a visitor");
        Links(layout).Should().Contain("/account/become-trainer",
            "a visitor is invited to offer trainings, and reaches the page through sign-in (ADR 0126)");
    }

    /// <summary>
    /// The bar's sections, are marked for the phone's second row.
    /// </summary>
    /// <remarks>
    /// The stylesheet moves these two links under the brand on a phone, so a link that loses the
    /// class goes back to pushing the menus off the screen.
    /// </remarks>
    [Fact]
    public void TheBarsSections_AreMarkedForThePhonesSecondRow()
    {
        // Arrange
        this.AddAuthorization().SetNotAuthorized();

        // Act
        var layout = Render<MainLayout>();

        // Assert
        layout.FindAll("a.th-bar-section").Select(link => link.GetAttribute("href"))
            .Should().Equal("/catalog", "/account/become-trainer");
    }

    /// <summary>
    /// The account's name, can leave a narrow bar, and the button keeps its own.
    /// </summary>
    /// <remarks>
    /// Below the desktop the stylesheet hides the element that holds the name. The initials stay
    /// outside it, and the button is named by its label rather than by the name it shows.
    /// </remarks>
    [Fact]
    public void TheAccountsName_CanLeaveANarrowBar_AndTheButtonKeepsItsOwn()
    {
        // Arrange
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("alice");
        authorization.SetClaims(
            new Claim(SessionClaims.Firstname, "Alice"),
            new Claim(SessionClaims.Lastname, "Martin"));

        // Act
        var layout = Render<MainLayout>();

        // Assert
        layout.FindAll("button[aria-label='Account menu'] .th-account-name")
            .Should().ContainSingle().Which.TextContent.Should().Be("Alice Martin");
        layout.FindAll("button[aria-label='Account menu'] .th-avatar")
            .Should().ContainSingle().Which.TextContent.Trim().Should().Be("AM");
    }

    /// <summary>
    /// The open menu, offers the trainer's space, and no sign-in.
    /// </summary>
    [Fact]
    public void TheOpenMenu_OffersTheTrainersSpace_AndNoSignIn()
    {
        // Arrange
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("alice");
        authorization.SetPolicies(SessionPolicies.Trainer, SessionPolicies.Member);

        var layout = Render<MainLayout>();

        // Act
        layout.Find("button[aria-label='Account menu']").Click();

        // Assert
        layout.WaitForAssertion(() =>
            Links(layout).Should().Contain("/account/calendar").And.Contain("/calendar").And.Contain("/participants").And.Contain("/trainings").And.Contain("/make-ups").And.Contain("/profile"));
        Links(layout).Should().Contain("/catalog");
        Links(layout).Should().NotContain("/login",
            "a signed-in trainer is not invited to sign in again");
        Links(layout).Should().NotContain("/administration/attendance");
        Links(layout).Should().NotContain("/administration/trainers",
            "the administration's doors are the role's, not everybody's (ADR 0051)");
    }

    /// <summary>
    /// The open menu, offers a member their account and none of the trainer's doors (ADR 0126).
    /// </summary>
    [Fact]
    public void TheOpenMenu_OffersAMemberTheirAccount_AndNoneOfTheTrainersDoors()
    {
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("grace");
        authorization.SetPolicies(SessionPolicies.Member);

        var layout = Render<MainLayout>();

        layout.Find("button[aria-label='Account menu']").Click();

        layout.WaitForAssertion(() => Links(layout).Should().Contain("/account").And.Contain("/account/calendar"));
        Links(layout).Should().NotContain("/calendar").And.NotContain("/make-ups").And.NotContain("/trainings", "a member offers no trainings");
        Links(layout).Should().NotContain("/participants");
        Links(layout).Should().NotContain("/profile", "a member has no trainer profile");
    }

    /// <summary>
    /// The invitation to offer trainings, is not made to somebody who already does.
    /// </summary>
    [Fact]
    public void ATrainer_IsNotInvitedToOfferTrainings()
    {
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("alice");
        authorization.SetPolicies(SessionPolicies.Trainer);

        var layout = Render<MainLayout>();

        Links(layout).Should().NotContain("/account/become-trainer");
    }

    /// <summary>
    /// The open menu, offers an administrator the administration doors too.
    /// </summary>
    /// <remarks>
    /// Hiding them from everyone else is courtesy, not security — the API refuses the calls
    /// behind <c>AdministratorPolicy</c> whatever the browser renders (ADR 0051, ADR 0054) — but
    /// an operator whose doors do not show has to type addresses from memory, which is its own
    /// kind of broken.
    /// </remarks>
    [Fact]
    public void TheOpenMenu_OffersAnAdministratorTheAdministrationDoorsToo()
    {
        // Arrange
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("root");
        authorization.SetRoles(SessionRoles.Administrator);

        var layout = Render<MainLayout>();

        // Act
        layout.Find("button[aria-label='Account menu']").Click();

        // Assert
        layout.WaitForAssertion(() =>
            Links(layout).Should().Contain("/administration")
                .And.Contain("/administration/trainers")
                .And.Contain("/administration/trainings")
                .And.Contain("/administration/outbox")
                .And.Contain("/administration/attendance")
                .And.Contain("/administration/feedback")
                .And.Contain("/administration/comment-reports")
                .And.Contain("/administration/room-closures")
                .And.Contain("/password", "an administrator changes their own password too (ADR 0160)"));

        Links(layout).Should().NotContain("/calendar").And.NotContain("/participants").And.NotContain("/trainings").And.NotContain("/profile",
            "an administrator is nobody's trainer: these links lead to a 403 (ADR 0078)");
    }

    /// <summary>An administrator cannot open participant history or a private calendar even with a trainer claim.</summary>
    [Fact]
    public void TheOpenMenu_KeepsParticipantHistoryFromAnAdministratorWithATrainerClaim()
    {
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("root");
        authorization.SetRoles(SessionRoles.Administrator);
        authorization.SetPolicies(SessionPolicies.Trainer);

        var layout = Render<MainLayout>();
        layout.Find("button[aria-label='Account menu']").Click();

        layout.WaitForAssertion(() => Links(layout).Should().Contain("/administration").And.Contain("/trainings"));
        Links(layout).Should().NotContain("/participants").And.NotContain("/calendar").And.NotContain("/account/calendar");
    }

    /// <summary>
    /// The menu, names the person the claims name.
    /// </summary>
    /// <remarks>
    /// The claims are the token's own (<c>firstname</c>, <c>lastname</c>), minted at sign-in for
    /// a trainer's account and carried through the cookie verbatim — so the name costs no call.
    /// </remarks>
    [Fact]
    public void TheMenu_NamesThePersonTheClaimsName()
    {
        // Arrange
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("alice");
        authorization.SetClaims(
            new Claim("firstname", "Alice"),
            new Claim("lastname", "Martin"));

        // Act
        var layout = Render<MainLayout>();

        // Assert
        Activator(layout).TextContent.Should().Contain("Alice Martin",
            "the corner identifies the signed-in person at a glance, by name");
    }

    /// <summary>
    /// The menu, falls back to the accounts name, when the token names no person.
    /// </summary>
    /// <remarks>
    /// An administrator's token carries no <c>firstname</c> and no <c>lastname</c> — an account
    /// is not a person with a profile — so the account's own name is what shows.
    /// </remarks>
    [Fact]
    public void TheMenu_FallsBackToTheAccountsName_WhenTheTokenNamesNoPerson()
    {
        // Arrange
        this.AddAuthorization().SetAuthorized("root");

        // Act
        var layout = Render<MainLayout>();

        // Assert
        Activator(layout).TextContent.Should().Contain("root");
        Activator(layout).TextContent.Should().Contain("R",
            "with no photo the avatar shows initials rather than a placeholder face");
    }

    /// <summary>
    /// The menu, shows the portrait, when there is one to show.
    /// </summary>
    /// <remarks>
    /// The address comes from the same one read the standing comes from, and it is the
    /// authenticated route with the photo's identity as a cache buster — never the public
    /// portrait route, which answers 404 for a suspended trainer (ADR 0063).
    /// </remarks>
    [Fact]
    public void TheMenu_ShowsThePortrait_WhenThereIsOneToShow()
    {
        // Arrange
        const string Address =
            "api/Trainer/9d1f7f2e-0e4a-4a1e-9f5f-2b3c4d5e6f70/photo?v=2b3c4d5e-6f70-4a1e-9f5f-9d1f7f2e0e4a";

        Portrait.Setup(source => source.FindOwnPortraitAsync()).ReturnsAsync(Address);
        this.AddAuthorization().SetAuthorized("alice");

        // Act
        var layout = Render<MainLayout>();

        // Assert
        layout.WaitForAssertion(() => layout.FindAll("img")
            .Should().Contain(image => image.GetAttribute("src") == Address));
    }

    /// <summary>
    /// Signing out from the menu, ends the session at the BFF.
    /// </summary>
    [Fact]
    public void SigningOutFromTheMenu_EndsTheSessionAtTheBff()
    {
        // Arrange
        var session = new Mock<IBffSessionClient>();
        Services.AddSingleton(session.Object);
        this.AddAuthorization().SetAuthorized("alice");

        var layout = Render<MainLayout>();
        layout.Find("button[aria-label='Account menu']").Click();

        // Act
        layout.WaitForAssertion(() => layout.FindAll(".mud-menu-item")
            .Should().Contain(item => item.TextContent.Contains("Sign out", StringComparison.Ordinal)));
        layout.FindAll(".mud-menu-item")
            .Single(item => item.TextContent.Contains("Sign out", StringComparison.Ordinal))
            .Click();

        // Assert
        layout.WaitForAssertion(() =>
            session.Verify(client => client.LogoutAsync(), Times.Once,
                "signing out is the BFF's business — it holds the only copy of the token (ADR 0009)"));
    }

    /// <summary>
    /// The brand, leads home.
    /// </summary>
    [Fact]
    public void TheBrand_LeadsHome()
    {
        // Arrange
        this.AddAuthorization().SetNotAuthorized();

        // Act
        var layout = Render<MainLayout>();

        // Assert
        layout.FindAll("a")
            .Single(anchor => anchor.TextContent.Trim() == "TrainingHub")
            .GetAttribute("href")
            .Should().Be("/", "the brand is the way home, and home is the catalog now (ADR 0074)");
    }

    /// <summary>
    /// The theme toggle, persists the choice and repaints the document.
    /// </summary>
    /// <remarks>
    /// Two writes, and the fact exists because dropping either is silent. The storage is what the
    /// next visit reads — a color is exactly what belongs in localStorage now that ADR 0009 took
    /// the credential out of it. The attribute is what <em>this</em> page is painted by: the
    /// sheet's dark block outranks the variables MudBlazor rewrites, so a toggle that only told C#
    /// would leave a visitor who asked for light sitting in the dark (ADR 0077).
    /// </remarks>
    [Fact]
    public void TheThemeToggle_PersistsTheChoiceAndRepaintsTheDocument()
    {
        // Arrange
        this.AddAuthorization().SetNotAuthorized();

        var layout = Render<MainLayout>();

        // Act
        layout.Find("button[aria-label='Toggle theme']").Click();

        // Assert
        layout.WaitForAssertion(() => JSInterop.Invocations
            .Should().Contain(invocation =>
                invocation.Identifier == "localStorage.setItem"
                && Equals(invocation.Arguments[0], "theme")
                && Equals(invocation.Arguments[1], "dark")));

        JSInterop.Invocations
            .Should().Contain(invocation =>
                invocation.Identifier == "document.documentElement.setAttribute"
                && Equals(invocation.Arguments[0], "data-theme")
                && Equals(invocation.Arguments[1], "dark"),
                "the page is painted from the attribute, so the toggle has to move it (ADR 0077)");
    }

    /// <summary>
    /// The theme the document already wears, is the one the layout starts from.
    /// </summary>
    /// <remarks>
    /// The layout no longer decides: the head's script did, before the first paint, and this reads
    /// its answer back (ADR 0077). Proved through the toggle rather than through the palette —
    /// markup carries MudBlazor's generated styles, which are not this suite's to read. If the
    /// document's "dark" was taken, the next toggle stores "light"; if it was ignored, this stores
    /// "dark" and fails.
    /// </remarks>
    [Fact]
    public void TheThemeTheDocumentAlreadyWears_IsTheOneTheLayoutStartsFrom()
    {
        // Arrange
        this.AddAuthorization().SetNotAuthorized();
        JSInterop.Setup<string?>("document.documentElement.getAttribute", "data-theme")
            .SetResult("dark");

        var layout = Render<MainLayout>();

        // Act
        layout.Find("button[aria-label='Toggle theme']").Click();

        // Assert
        layout.WaitForAssertion(() => JSInterop.Invocations
            .Should().Contain(invocation =>
                invocation.Identifier == "localStorage.setItem"
                && Equals(invocation.Arguments[1], "light")));
    }

    /// <summary>
    /// The theme toggle, the browser refused the storage, still repaints the document.
    /// </summary>
    /// <remarks>
    /// A browser that blocks site data throws on <c>localStorage</c>, on the write as on the read
    /// the head's script already guards. Unguarded, the refusal reached the framework as an
    /// unhandled error and, worse, the attribute was never written — so the one visitor who cannot
    /// keep a preference could not have one for the page in front of them either. The paint goes
    /// first and the storage is allowed to fail: the choice lasts for this visit (ADR 0077).
    /// </remarks>
    [Fact]
    public void TheThemeToggle_TheBrowserRefusedTheStorage_StillRepaintsTheDocument()
    {
        // Arrange
        this.AddAuthorization().SetNotAuthorized();
        JSInterop.SetupVoid("localStorage.setItem", _ => true)
            .SetException(new JSException("SecurityError: The operation is insecure."));

        var layout = Render<MainLayout>();

        // Act
        layout.Find("button[aria-label='Toggle theme']").Click();

        // Assert
        layout.WaitForAssertion(() => JSInterop.Invocations
            .Should().Contain(invocation =>
                invocation.Identifier == "document.documentElement.setAttribute"
                && Equals(invocation.Arguments[0], "data-theme")
                && Equals(invocation.Arguments[1], "dark"),
                "the page in front of the visitor is theirs to repaint whether or not it is remembered"));
    }

    /// <summary>
    /// The document that cannot be asked, starts the layout from light.
    /// </summary>
    /// <remarks>
    /// The fallback the head's script takes when it cannot read either, so the toggle and the
    /// paint cannot disagree about where they started. Proved through the toggle, like the fact
    /// above it: from light, the next choice stored is dark.
    /// </remarks>
    [Fact]
    public void TheDocumentThatCannotBeAsked_StartsTheLayoutFromLight()
    {
        // Arrange
        this.AddAuthorization().SetNotAuthorized();
        JSInterop.Setup<string?>("document.documentElement.getAttribute", "data-theme")
            .SetException(new JSException("document is not available"));

        var layout = Render<MainLayout>();

        // Act
        layout.Find("button[aria-label='Toggle theme']").Click();

        // Assert
        layout.WaitForAssertion(() => JSInterop.Invocations
            .Should().Contain(invocation =>
                invocation.Identifier == "localStorage.setItem"
                && Equals(invocation.Arguments[1], "dark")));
    }

    private static AngleSharp.Dom.IElement Activator(IRenderedComponent<MainLayout> layout) =>
        layout.Find("button[aria-label='Account menu']");

    private static IReadOnlyList<string?> Links(IRenderedComponent<MainLayout> layout) =>
        [.. layout.FindAll("a").Select(anchor => anchor.GetAttribute("href"))];

    /// <summary>
    /// Signing out from the menu, the BFF refused, says so and stays signed in.
    /// </summary>
    /// <remarks>
    /// A failed sign-out leaves the session alive, and pretending otherwise would strand a person
    /// who believes they left: nothing is announced, nobody is navigated, and the sentence on
    /// screen is the page's own rather than the exception's.
    /// </remarks>
    [Fact]
    public void SigningOutFromTheMenu_TheBffRefused_SaysSoAndStaysSignedIn()
    {
        // Arrange
        var session = new Mock<IBffSessionClient>();
        session
            .Setup(client => client.LogoutAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("bff/logout answered 500"));
        Services.AddSingleton(session.Object);

        var notifier = new Mock<IAuthenticationStateNotifier>();
        Services.AddSingleton(notifier.Object);

        this.AddAuthorization().SetAuthorized("alice");

        var layout = Render<MainLayout>();
        layout.Find("button[aria-label='Account menu']").Click();

        // Act
        layout.WaitForAssertion(() => layout.FindAll(".mud-menu-item")
            .Should().Contain(item => item.TextContent.Contains("Sign out", StringComparison.Ordinal)));
        layout.FindAll(".mud-menu-item")
            .Single(item => item.TextContent.Contains("Sign out", StringComparison.Ordinal))
            .Click();

        // Assert
        layout.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Sign-out failed. Try again in a moment."));
        notifier.Verify(n => n.NotifyAuthenticationChanged(), Times.Never);
        Services.GetRequiredService<NavigationManager>().Uri.Should().NotEndWith("/login");
    }
}
