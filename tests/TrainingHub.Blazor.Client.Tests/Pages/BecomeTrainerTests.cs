using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for the page through which a member becomes a trainer (ADR 0126).
/// </summary>
public sealed class BecomeTrainerTests : ComponentTest
{
    private readonly Mock<IAuthClient> _authClient = new();
    private readonly Mock<IBffSessionClient> _session = new();
    private readonly Mock<IAuthenticationStateNotifier> _authentication = new();

    /// <summary>
    /// Become trainer tests.
    /// </summary>
    public BecomeTrainerTests()
    {
        Services.AddSingleton(_authClient.Object);
        Services.AddSingleton(_session.Object);
        Services.AddSingleton(_authentication.Object);
    }

    /// <summary>
    /// The form starts from the account: a member who changes nothing becomes a trainer under their
    /// own name and address, and is told so, signed in afresh and taken to complete their profile.
    /// </summary>
    [Fact]
    public void Submitting_TheAccountsOwnNameAndAddress_MakesATrainerAndOpensTheProfile()
    {
        AMember();
        _session.Setup(client => client.BecomeTrainerAsync(It.IsAny<BecomeTrainerHttpRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ProblemDetails?)null);
        var navigation = Services.GetRequiredService<NavigationManager>();

        var page = Render<BecomeTrainer>();
        Submit(page);

        page.WaitForAssertion(() => navigation.Uri.Should().Be("http://localhost/profile"));
        _session.Verify(client => client.BecomeTrainerAsync(
            It.Is<BecomeTrainerHttpRequest>(request =>
                request.Firstname == "Grace"
                && request.Lastname == "Hopper"
                && request.ContactEmail == "grace@example.com"),
            It.IsAny<CancellationToken>()), Times.Once);
        _authentication.Verify(notifier => notifier.NotifyAuthenticationChanged(), Times.Once);
        Shown().Should().ContainSingle().Which.Message
            .Should().Be("You are now a trainer. Complete your profile, then publish your first training.");
    }

    /// <summary>
    /// A refusal shows the API's own sentence and keeps the member on the page.
    /// </summary>
    [Fact]
    public void Submitting_Refused_ShowsTheApisOwnSentence()
    {
        AMember();
        var problem = new ProblemDetails { Title = "Conflict", Status = 409 };
        problem.AdditionalProperties["errors"] = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(
            """{"":["This account already offers trainings."]}""");
        _session.Setup(client => client.BecomeTrainerAsync(It.IsAny<BecomeTrainerHttpRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(problem);

        var page = Render<BecomeTrainer>();
        Submit(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("This account already offers trainings."));
        _authentication.Verify(notifier => notifier.NotifyAuthenticationChanged(), Times.Never);
    }

    /// <summary>
    /// A trainer arriving here is taken to the profile they already have.
    /// </summary>
    [Fact]
    public void ATrainer_IsTakenToTheirProfile()
    {
        _authClient.Setup(client => client.GetCurrentAccountAsync()).ReturnsAsync(Account(isTrainer: true));
        var navigation = Services.GetRequiredService<NavigationManager>();

        Render<BecomeTrainer>();

        navigation.Uri.Should().Be("http://localhost/profile");
    }

    private void AMember() =>
        _authClient.Setup(client => client.GetCurrentAccountAsync()).ReturnsAsync(Account(isTrainer: false));

    private static AccountHttpResponse Account(bool isTrainer) => new()
    {
        Id = Guid.NewGuid(),
        Username = "grace",
        Email = "grace@example.com",
        EmailVerified = true,
        Firstname = "Grace",
        Lastname = "Hopper",
        IsTrainer = isTrainer
    };

    // MudForm validates asynchronously, so the button is still disabled on the render that follows
    // the prefill; waiting is what makes the click real rather than a no-op.
    private static void Submit(IRenderedComponent<BecomeTrainer> page)
    {
        var submit = () => page.Find(".th-become-trainer-submit");
        page.WaitForState(() => !submit().HasAttribute("disabled"));
        submit().Click();
    }
}
