using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>The private page cannot turn a stale link into acceptance of a later offer.</summary>
public sealed class WaitingListTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _client = new();
    private readonly Guid _session = Guid.CreateVersion7();
    private readonly WaitingEntryHttpResponse _entry = new()
    {
        Id = Guid.CreateVersion7(),
        AmountIncludingVat = 544.50,
        ExpiresAt = new DateTimeOffset(2027, 4, 2, 8, 15, 30, TimeSpan.Zero),
        Occurrences = [new()
        {
            StartsAt = new DateTimeOffset(2027, 4, 3, 8, 0, 0, TimeSpan.Zero),
            EndsAt = new DateTimeOffset(2027, 4, 3, 12, 0, 0, TimeSpan.Zero)
        }]
    };

    /// <summary>Registers a client that reads the current offer.</summary>
    public WaitingListTests()
    {
        Services.AddSingleton(_client.Object);
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry);
        _client.Setup(client => client.GetSessionPrerequisitesAsync(_session)).ReturnsAsync(new SessionPrerequisitesHttpResponse());
    }

    /// <summary>A link that belongs to a different request cannot claim or decline this one.</summary>
    [Fact]
    public void OldLink_DoesNotExposeTheCurrentOffer()
    {
        var page = Render<WaitingList>(parameters => parameters
            .Add(component => component.TrainingSessionId, _session)
            .Add(component => component.WaitingEntryId, Guid.CreateVersion7()));

        page.Find(".th-waiting-notice").TextContent.Should().Contain("expired");
        page.FindAll(".th-accept-offer, .th-leave-list, .th-join-list").Should().BeEmpty();
    }

    /// <summary>A late invitation names the remote seat before asking for consent.</summary>
    [Fact]
    public void RemoteInvitation_ExplainsTheSeatBeforeAcceptance()
    {
        _entry.Remote = true;
        _entry.LateInvitation = true;
        var page = Render<WaitingList>(parameters => parameters
            .Add(component => component.TrainingSessionId, _session)
            .Add(component => component.WaitingEntryId, _entry.Id));

        page.Markup.Should().Contain("Invitation after enrollment closed");
        page.Find(".th-accept-offer").TextContent.Should().Contain("remotely");
        _client.Verify(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, null), Times.Never);
    }

    /// <summary>A stale invitation reloads the offer and waits for another click.</summary>
    [Fact]
    public void ChangedDates_RequireAnotherClickWithTheNewRevision()
    {
        _entry.LateInvitation = true;
        _entry.OfferRevision = "first";
        var updated = new WaitingEntryHttpResponse
        {
            Id = _entry.Id,
            LateInvitation = true,
            OfferRevision = "second",
            ExpiresAt = _entry.ExpiresAt,
            Occurrences = _entry.Occurrences
        };
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry).ReturnsAsync(updated);
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "first", null))
            .ThrowsAsync(new ApiException("Changed", 409, null, new Dictionary<string, IEnumerable<string>>(), null));
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));
        page.Find(".th-accept-offer").Click();
        page.WaitForAssertion(() => page.FindAll(".th-waiting-notice").Should().ContainSingle());
        _client.Verify(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "second", null), Times.Never);
        page.Find(".th-accept-offer").Click();
        page.WaitForAssertion(() => _client.Verify(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "second", null), Times.Once));
    }

    /// <summary>Once enrollment is closed there is nothing to join, whether or not a request was left.</summary>
    [Fact]
    public void ClosedEnrollment_NeverOffersToJoin()
    {
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.EnrollmentClosed());

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-waiting-notice").TextContent.Should().Contain("Enrollment has closed.");
        page.FindAll(".th-join-list, .th-leave-list, .th-accept-offer").Should().BeEmpty();
    }

    /// <summary>Without a request, joining is offered while enrollment is open.</summary>
    [Fact]
    public void OpenEnrollment_OffersToJoin()
    {
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.NotFound());

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-join-list").Should().ContainSingle();
        page.FindAll(".th-waiting-notice").Should().BeEmpty();
    }

    /// <summary>Declining a late invitation, or leaving a request kept at the close, leads to no new request.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeavingAfterTheClose_DoesNotOfferToJoinAgain(bool invited)
    {
        _entry.LateInvitation = invited;
        _entry.ExpiresAt = invited ? _entry.ExpiresAt : null;
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session))
            .ReturnsAsync(_entry).ThrowsAsync(ApiExceptions.EnrollmentClosed());
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-leave-list").Click();

        page.WaitForAssertion(() => page.FindAll(".th-leave-list").Should().BeEmpty());
        page.FindAll(".th-join-list").Should().BeEmpty();
        _client.Verify(client => client.LeaveWaitingListAsync(_session, _entry.Id), Times.Once);
    }

    /// <summary>A reload that fails says nothing about the invitation, which may still stand.</summary>
    [Fact]
    public void RefusedAcceptance_ThenAFailedReload_ReportsTheFailure()
    {
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session))
            .ReturnsAsync(_entry).ThrowsAsync(ApiExceptions.Unreachable());
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, null))
            .ThrowsAsync(ApiExceptions.Unreachable());
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Should().Contain("Unable to update the waiting list."));
        page.FindAll(".th-join-list, .th-accept-offer").Should().BeEmpty();
    }

    /// <summary>Waiting without a reservation never offers acceptance.</summary>
    [Fact]
    public void Waiting_CanLeaveButCannotAccept()
    {
        _entry.ExpiresAt = null;
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-waiting-status").TextContent.Should().Contain("waiting");
        page.FindAll(".th-leave-list").Should().ContainSingle();
        page.FindAll(".th-accept-offer").Should().BeEmpty();
    }

    /// <summary>
    /// An offer names a day awaiting a new date as the former slot it is, so nobody accepts a seat
    /// for a date that no longer stands (ENR-55).
    /// </summary>
    [Fact]
    public void AnOffer_NamesADayAwaitingANewDateAsAFormerSlot()
    {
        var dated = _entry.Occurrences.Single();
        var undated = new SessionOccurrenceHttpResponse
        {
            StartsAt = dated.StartsAt.AddDays(-1),
            EndsAt = dated.EndsAt.AddDays(-1),
            Postponed = true
        };
        _entry.Occurrences = [undated, dated];

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-waiting-occurrence").Select(day => day.TextContent.Trim()).Should().Equal(
            $"Was planned for {SessionTimes.Day(undated.StartsAt)}, {SessionTimes.Time(undated.StartsAt)} – {SessionTimes.Time(undated.EndsAt)}. New date pending.",
            $"{SessionTimes.Day(dated.StartsAt)}, {SessionTimes.Time(dated.StartsAt)} – {SessionTimes.Time(dated.EndsAt)}");
        page.FindAll(".th-accept-offer").Should().ContainSingle();
    }

    /// <summary>Only retry the invitation the member chose.</summary>
    [Fact]
    public async Task TravelWarning_AcceptanceRetriesTheSameOffer()
    {
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, null))
            .ThrowsAsync(ApiExceptions.TravelWarning("current"));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        await page.InvokeAsync(() => page.Find(".th-accept-offer").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("15/60 min"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Accept and continue").Click();

        page.WaitForAssertion(() => _client.Verify(client => client.AcceptSeatOfferAsync(_session, _entry.Id, "current", null, null), Times.Once));
    }

    /// <summary>A click at expiry refreshes state and explains why no enrollment was made.</summary>
    [Fact]
    public void ExpiredWhileOpen_ShowsTheDeadlineThenReadsAgain()
    {
        var expired = new ApiException("Expired", 404, null, new Dictionary<string, IEnumerable<string>>(), null);
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry).ThrowsAsync(expired);
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, null)).ThrowsAsync(expired);
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-offer-deadline").TextContent.Should().Contain("10:15:30");
        page.Markup.Should().Contain("544.50");
        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Should().Contain("expired"));
        page.FindAll(".th-accept-offer").Should().BeEmpty();
        _client.Verify(client => client.GetWaitingEntryAsync(_session), Times.Exactly(2));
    }

    /// <summary>
    /// An offer and a late invitation take the same declaration as an enrollment, and send the text
    /// it was made about (ENR-91).
    /// </summary>
    /// <param name="invited">Whether the trainer invited the member after the close.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Prerequisites_AreDeclared_BeforeAnOfferIsAccepted(bool invited)
    {
        _entry.LateInvitation = invited;
        _client.Setup(client => client.GetSessionPrerequisitesAsync(_session))
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Basic SQL.", Reference = "first" });
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-prerequisites-text").TextContent.Should().Be("Basic SQL.");
        page.Find(".th-accept-offer").HasAttribute("disabled").Should().BeTrue();

        page.Find(".th-prerequisites input[type=checkbox]").Change(true);
        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => _client.Verify(
            client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, "first"), Times.Once));
    }

    /// <summary>
    /// A text changed since the member read it is refused, and the page shows the current one with
    /// nothing declared about it (ENR-92).
    /// </summary>
    [Fact]
    public void PrerequisitesChangedMeanwhile_ShowTheNewText_AndAskAgain()
    {
        _client.SetupSequence(client => client.GetSessionPrerequisitesAsync(_session))
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Basic SQL.", Reference = "first" })
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Advanced SQL.", Reference = "second" });
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, "first"))
            .ThrowsAsync(ApiExceptions.PrerequisitesChanged());
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-prerequisites input[type=checkbox]").Change(true);
        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => page.Find(".th-prerequisites-text").TextContent.Should().Be("Advanced SQL."));
        page.Find(".th-waiting-notice").TextContent.Should().Contain("The prerequisites changed since you read them.");
        page.Find(".th-accept-offer").HasAttribute("disabled").Should().BeTrue();
        _client.Verify(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, "second"), Times.Never);
    }

    /// <summary>A member who waits without an offer takes no seat, so nothing is asked of them (ENR-91).</summary>
    [Fact]
    public void Waiting_AsksForNoDeclaration()
    {
        _entry.ExpiresAt = null;
        _client.Setup(client => client.GetSessionPrerequisitesAsync(_session))
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Basic SQL.", Reference = "first" });

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-prerequisites").Should().BeEmpty();
        _client.Verify(client => client.GetSessionPrerequisitesAsync(_session), Times.Never);
    }
}
