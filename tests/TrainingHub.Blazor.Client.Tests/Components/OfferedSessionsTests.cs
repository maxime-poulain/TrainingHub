using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>
/// The sessions under a catalog sheet, as a visitor and as a member see them (ADR 0128).
/// </summary>
public sealed class OfferedSessionsTests : ComponentTest
{
    private static readonly Guid TrainingId = Guid.CreateVersion7();

    private readonly Mock<IOfferedSessionClient> _sessions = new();

    /// <summary>Registers the offer's client and the dialogs.</summary>
    public OfferedSessionsTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(new Mock<IDialogService>().Object);
    }

    /// <summary>
    /// A visitor reads when, how, where, the price and the seats left, and is sent to sign in and
    /// brought back to this training.
    /// </summary>
    [Fact]
    public void AVisitor_ReadsTheSession_AndIsSentToSignIn()
    {
        AddAuthorization();
        Offering(OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 3));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.FindAll(".th-offered-session").Should().ContainSingle());
        list.Find(".th-offered-mode").TextContent.Trim().Should().Be("On site or remote");
        list.Find(".th-offered-price").TextContent.Trim().Should().Be("544.50 € incl. VAT (450.00 € excl. VAT)");
        list.Find(".th-offered-onsite").TextContent.Trim().Should().Be("Seats left on site: 3");
        list.Find(".th-offered-remote").TextContent.Trim().Should().Be("Remote: no limit on seats");
        list.Find(".th-offered-sign-in").GetAttribute("href")
            .Should().Be($"/login?returnUrl=%2Fcatalog%2F{TrainingId}");
        list.FindAll(".th-offered-enroll").Should().BeEmpty();
    }

    /// <summary>A member is offered to enroll once enrollment has opened.</summary>
    [Fact]
    public void AMember_IsOfferedToEnroll()
    {
        var authorization = AddAuthorization();
        authorization.SetAuthorized("grace");
        authorization.SetPolicies(SessionPolicies.Member);
        Offering(OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 3));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-enroll").HasAttribute("disabled").Should().BeFalse());
        list.FindAll(".th-offered-sign-in").Should().BeEmpty();
    }

    /// <summary>
    /// A session held in a room alone, with every seat taken, says so and offers nobody a way in.
    /// </summary>
    [Fact]
    public void AFullSession_SaysSo_AndOffersNoWayIn()
    {
        AddAuthorization();
        Offering(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 0));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-full").TextContent.Trim().Should().Be("Full"));
        list.FindAll(".th-offered-sign-in").Should().BeEmpty();
    }

    /// <summary>
    /// A full room beside a remote room does not close the session: it says the room is full, and
    /// still offers a way in.
    /// </summary>
    [Fact]
    public void AFullRoomBesideARemoteRoom_StillOffersAWayIn()
    {
        var authorization = AddAuthorization();
        authorization.SetAuthorized("grace");
        authorization.SetPolicies(SessionPolicies.Member);
        Offering(OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 0));

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-enroll").HasAttribute("disabled").Should().BeFalse());
        list.Find(".th-offered-onsite").TextContent.Trim().Should().Be("On site: Full");
        list.Find(".th-waiting-list").GetAttribute("href").Should().StartWith("/waiting-list/");
        list.FindAll(".th-offered-full").Should().BeEmpty();
    }

    /// <summary>A training offered in no session says so, and an unreachable offer says that instead.</summary>
    [Fact]
    public void NoSession_AndAnUnreachableOffer_AreToldApart()
    {
        AddAuthorization();
        Offering();

        var none = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));
        none.WaitForAssertion(() => none.FindAll(".th-offered-sessions-none").Should().ContainSingle());

        _sessions
            .Setup(client => client.GetOfferedSessionsByTrainingAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<int?>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var failed = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));
        failed.WaitForAssertion(() => failed.FindAll(".th-offered-sessions-failed").Should().ContainSingle());
    }

    private void Offering(params OfferedSessionHttpResponse[] sessions) =>
        _sessions
            .Setup(client => client.GetOfferedSessionsByTrainingAsync(TrainingId, 1, It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfOfferedSessionHttpResponse { Items = [.. sessions], TotalCount = sessions.Length });
}
