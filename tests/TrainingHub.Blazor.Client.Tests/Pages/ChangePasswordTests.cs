using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Pages.Password;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for the page on which an account changes its password, a member's or an
/// administrator's (ADR 0159, ADR 0160).
/// </summary>
public sealed class ChangePasswordTests : ComponentTest
{
    /// <summary>
    /// The three passwords reach the API as typed, and a change that went through is said and
    /// leads back to the account.
    /// </summary>
    [Fact]
    public void AChange_ReachesTheApi_AndLeadsBackToTheAccount()
    {
        AuthClient.Setup(client => client.ChangePasswordAsync(It.IsAny<ChangePasswordHttpRequest>()))
            .Returns(Task.CompletedTask);
        var navigation = Services.GetRequiredService<NavigationManager>();

        var page = Render<ChangePassword>();
        Fill(page, "the-current-password", "a-brand-new-password", "a-brand-new-password");
        Submit(page);

        page.WaitForAssertion(() => navigation.Uri.Should().Be("http://localhost/account"));
        AuthClient.Verify(client => client.ChangePasswordAsync(It.Is<ChangePasswordHttpRequest>(request =>
            request.CurrentPassword == "the-current-password"
            && request.NewPassword == "a-brand-new-password"
            && request.ConfirmNewPassword == "a-brand-new-password")), Times.Once);
        Shown().Should().ContainSingle().Which.Message.Should().Be("Your password was changed.");
    }

    /// <summary>
    /// An administrator's change leads back to the administration, the only space theirs
    /// (ADR 0160).
    /// </summary>
    [Fact]
    public void AnAdministratorsChange_LeadsBackToTheAdministration()
    {
        var authorization = this.AddAuthorization();
        authorization.SetAuthorized("admin");
        authorization.SetRoles(SessionRoles.Administrator);
        AuthClient.Setup(client => client.ChangePasswordAsync(It.IsAny<ChangePasswordHttpRequest>()))
            .Returns(Task.CompletedTask);
        var navigation = Services.GetRequiredService<NavigationManager>();

        var page = Render<ChangePassword>();
        page.FindAll("a").Should().Contain(link => link.GetAttribute("href") == "/administration",
            "not now leads where the administrator came from");
        Fill(page, "the-current-password", "a-brand-new-password", "a-brand-new-password");
        Submit(page);

        page.WaitForAssertion(() => navigation.Uri.Should().Be("http://localhost/administration"));
    }

    /// <summary>
    /// A refusal shows the API's own sentence and keeps the member on the page.
    /// </summary>
    [Fact]
    public void ARefusal_ShowsTheApisOwnSentence()
    {
        AuthClient.Setup(client => client.ChangePasswordAsync(It.IsAny<ChangePasswordHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithFieldErrors(("CurrentPassword", ["The password is incorrect."])));
        var navigation = Services.GetRequiredService<NavigationManager>();

        var page = Render<ChangePassword>();
        Fill(page, "not-the-password", "a-brand-new-password", "a-brand-new-password");
        Submit(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The password is incorrect."));
        Shown().Single().Severity.Should().Be(Severity.Error);
        navigation.Uri.Should().Be("http://localhost/");
    }

    /// <summary>
    /// A failure that is no refusal asks to try again, and never shows the generator's sentence.
    /// </summary>
    [Fact]
    public void AnUnexpectedFailure_AsksToTryAgain()
    {
        AuthClient.Setup(client => client.ChangePasswordAsync(It.IsAny<ChangePasswordHttpRequest>()))
            .ThrowsAsync(new HttpRequestException("the network is gone"));

        var page = Render<ChangePassword>();
        Fill(page, "the-current-password", "a-brand-new-password", "a-brand-new-password");
        Submit(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Your password could not be changed. Please try again."));
    }

    /// <summary>
    /// A confirmation that differs from the new password, keeps the form from being sent.
    /// </summary>
    [Fact]
    public void AMistypedConfirmation_SendsNothing()
    {
        var page = Render<ChangePassword>();
        Fill(page, "the-current-password", "a-brand-new-password", "a-different-password");

        page.WaitForAssertion(() => page.Markup.Should().Contain("Passwords do not match"));
        page.Find(".th-change-password-submit").HasAttribute("disabled").Should().BeTrue();
        AuthClient.Verify(client => client.ChangePasswordAsync(It.IsAny<ChangePasswordHttpRequest>()), Times.Never);
    }

    private static void Fill(IRenderedComponent<ChangePassword> page, string current, string replacement, string confirmation)
    {
        var fields = page.FindAll("input");
        fields[0].Input(current);
        fields[1].Input(replacement);
        fields[2].Input(confirmation);
    }

    // MudForm validates asynchronously, so the button is still disabled on the render that follows
    // the typing; waiting is what makes the click real rather than a no-op.
    private static void Submit(IRenderedComponent<ChangePassword> page)
    {
        var submit = () => page.Find(".th-change-password-submit");
        page.WaitForState(() => !submit().HasAttribute("disabled"));
        submit().Click();
    }
}
