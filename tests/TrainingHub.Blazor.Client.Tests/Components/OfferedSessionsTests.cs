using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Infrastructure;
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
        Services.AddSingleton(new Mock<IEnrollmentClient>().Object);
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

    /// <summary>SES-29. A class held elsewhere says in which city, and at which venue when it has a name.</summary>
    /// <param name="venue">What the other place is called, or none.</param>
    /// <param name="place">How the place reads.</param>
    [Theory]
    [InlineData("The Annex", "This class is held elsewhere: The Annex, Ghent")]
    [InlineData(null, "This class is held elsewhere: Ghent")]
    public void AMovedClass_SaysWhereItIsHeld(string? venue, string place)
    {
        AddAuthorization();
        var session = OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3);
        session.Occurrences[0].MovedToCity = "Ghent";
        session.Occurrences[0].MovedToVenue = venue;
        Offering(session);

        var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

        list.WaitForAssertion(() => list.Find(".th-offered-moved").TextContent.Trim().Should().Be(place));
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

    /// <summary>
    /// A day awaiting a new date is offered as the former slot it is, never as a date to keep free,
    /// in every language; the day that kept its date reads as it always did (ENR-55, #310).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="former">How a former slot is worded.</param>
    [Theory]
    [InlineData("en", "Was planned for {0}, {1} – {2}. New date pending.")]
    [InlineData("fr", "Était prévu le {0}, {1} – {2}. Nouvelle date à convenir.")]
    [InlineData("ru", "Было запланировано: {0}, {1} – {2}. Новая дата уточняется.")]
    public void ADayAwaitingANewDate_IsOfferedAsAFormerSlot_InEveryLanguage(string culture, string former)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            AddAuthorization();
            var session = OfferedSessionSamples.Offered("Onsite", onsiteLeft: 3);
            var dated = session.Occurrences.Single();
            var undated = new SessionOccurrenceHttpResponse
            {
                StartsAt = dated.StartsAt.AddDays(-7),
                EndsAt = dated.EndsAt.AddDays(-7),
                Postponed = true
            };
            session.Occurrences = [undated, dated];
            Offering(session);

            var list = Render<OfferedSessions>(parameters => parameters.Add(component => component.TrainingId, TrainingId));

            list.WaitForAssertion(() => list.FindAll(".th-offered-occurrence").Select(day => day.TextContent.Trim()).Should().Equal(
                string.Format(
                    CultureInfo.InvariantCulture,
                    former,
                    SessionTimes.Day(undated.StartsAt),
                    SessionTimes.Time(undated.StartsAt),
                    SessionTimes.Time(undated.EndsAt)),
                $"{SessionTimes.Day(dated.StartsAt)}, {SessionTimes.Time(dated.StartsAt)} – {SessionTimes.Time(dated.EndsAt)}"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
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
