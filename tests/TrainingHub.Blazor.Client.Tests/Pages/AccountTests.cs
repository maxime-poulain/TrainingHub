using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for a member's own account page (ADR 0126).
/// </summary>
public sealed class AccountTests : ComponentTest
{
    private readonly Mock<IAuthClient> _authClient = new();
    private readonly Mock<IFeedbackRightClient> _feedbackRight = new();

    /// <summary>
    /// Account tests.
    /// </summary>
    public AccountTests()
    {
        Services.AddSingleton(_authClient.Object);
        _feedbackRight.Setup(client => client.GetFeedbackRightAsync()).ReturnsAsync(FeedbackRightSamples.Open());
        Services.AddSingleton(_feedbackRight.Object);
        Services.AddSingleton(new Mock<IBffSessionClient>().Object);
        Services.AddSingleton(new Mock<IDialogService>().Object);
        Services.AddSingleton(new Mock<IAuthenticationStateNotifier>().Object);
    }

    /// <summary>
    /// A member's account, shows what they registered with, that their address is not proven yet,
    /// and no trainer profile to open.
    /// </summary>
    [Fact]
    public void AMembersAccount_ShowsTheirName_AndOffersNoTrainerProfile()
    {
        Answering(isTrainer: false, verified: false);

        var page = Render<Account>();

        page.WaitForAssertion(() => page.Find(".th-account-firstname").TextContent.Should().Be("Grace"));
        page.Find(".th-account-lastname").TextContent.Should().Be("Hopper");
        page.Find(".th-account-verification").TextContent.Trim()
            .Should().Be("Your email address is not verified yet. The banner above sends the link again.");
        page.FindAll(".th-account-profile").Should().BeEmpty();
        page.Find(".th-account-become-trainer").GetAttribute("href").Should().Be("/account/become-trainer");
        page.Markup.Should().Contain("Removes your account immediately and for good.");
    }

    /// <summary>
    /// Every account, member or trainer, offers the way to change its password (ADR 0159).
    /// </summary>
    /// <param name="isTrainer">Whether the account is somebody's trainer.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryAccount_OffersToChangeItsPassword(bool isTrainer)
    {
        Answering(isTrainer, verified: true);

        var page = Render<Account>();

        page.WaitForAssertion(() => page.Find(".th-account-change-password")
            .GetAttribute("href").Should().Be("/password"));
    }

    /// <summary>
    /// A trainer's account, links to their trainer profile and warns that leaving takes their
    /// trainings too.
    /// </summary>
    [Fact]
    public void ATrainersAccount_LinksTheirProfile_AndWarnsTheirTrainingsLeaveWithThem()
    {
        Answering(isTrainer: true, verified: true);

        var page = Render<Account>();

        page.WaitForAssertion(() => page.Find(".th-account-profile").GetAttribute("href").Should().Be("/profile"));
        page.Find(".th-account-verification").TextContent.Trim().Should().Be("Your email address is verified.");
        page.FindAll(".th-account-become-trainer").Should().BeEmpty("a trainer already offers trainings");
        page.Markup.Should().Contain("your trainings and your portrait");
    }

    /// <summary>
    /// An account that could not be read, says so in the page's own words and returns to the catalog.
    /// </summary>
    [Fact]
    public void AnAccountThatCouldNotBeRead_SaysSoAndReturnsToTheCatalog()
    {
        _authClient.Setup(client => client.GetCurrentAccountAsync()).ThrowsAsync(new HttpRequestException("down"));
        var navigation = Services.GetRequiredService<NavigationManager>();

        var page = Render<Account>();

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Your account could not be loaded. Try again in a moment."));
        navigation.Uri.Should().Be("http://localhost/");
    }

    /// <summary>The space opens on the end of a suspension, before what the member registered with.</summary>
    [Fact]
    public void ASuspendedMember_ReadsWhenTheyCanAnswerAgainFirst()
    {
        Answering(isTrainer: false, verified: true);
        _feedbackRight.Setup(client => client.GetFeedbackRightAsync()).ReturnsAsync(FeedbackRightSamples.Suspended());

        var page = Render<Account>();

        page.WaitForAssertion(() => page.Find(".th-suspension-end").TextContent.Should().Contain("Sunday, 30 May 2027 at 12:00"));
        page.Markup.IndexOf("th-suspension-end", StringComparison.Ordinal)
            .Should().BeLessThan(page.Markup.IndexOf("th-account-firstname", StringComparison.Ordinal));
    }

    /// <summary>When the right to answer cannot be read, the section alone says so and the account stays usable.</summary>
    [Fact]
    public void ARightThatCannotBeRead_LeavesTheRestOfTheAccountUsable()
    {
        Answering(isTrainer: false, verified: true);
        _feedbackRight.Setup(client => client.GetFeedbackRightAsync()).ThrowsAsync(ApiExceptions.Unreachable());

        var page = Render<Account>();

        page.WaitForAssertion(() => page.FindAll(".th-feedback-right-retry").Should().ContainSingle());
        page.Find(".th-account-firstname").TextContent.Should().Be("Grace");
        page.FindAll(".th-account-change-password").Should().ContainSingle();
        Shown().Should().BeEmpty();
    }

    private void Answering(bool isTrainer, bool verified) =>
        _authClient.Setup(client => client.GetCurrentAccountAsync()).ReturnsAsync(new AccountHttpResponse
        {
            Id = Guid.NewGuid(),
            Username = "grace",
            Email = "grace@example.com",
            EmailVerified = verified,
            Firstname = "Grace",
            Lastname = "Hopper",
            IsTrainer = isTrainer
        });
}
