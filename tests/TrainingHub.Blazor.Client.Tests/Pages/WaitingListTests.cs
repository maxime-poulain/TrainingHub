using System.Globalization;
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

/// <summary>The private page cannot turn a stale link into acceptance of a later offer.</summary>
public sealed class WaitingListTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _client = new();
    private readonly Mock<ICatalogClient> _catalog = new();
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
        Services.AddSingleton(_catalog.Object);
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
    public void ClosedEnrollment_NeverOffersToJoin() =>
        NothingToJoin(ApiExceptions.EnrollmentClosed(), "Enrollment has closed.");

    /// <summary>
    /// Before enrollment opens there is nothing to join either, as after the seat held for the member ended
    /// and they come back (WAI-12).
    /// </summary>
    [Fact]
    public void BeforeTheOpening_NeverOffersToJoin() =>
        NothingToJoin(ApiExceptions.EnrollmentNotOpen(), "Enrollment has not opened yet.");

    /// <summary>Without a request, joining is offered while enrollment is open.</summary>
    [Fact]
    public void OpenEnrollment_OffersToJoin()
    {
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.NotFound());

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-join-list").Should().ContainSingle();
        page.FindAll(".th-waiting-notice").Should().BeEmpty();
    }

    /// <summary>
    /// Leaving the list or declining a seat asks first and says what the member loses. Backing out
    /// sends nothing.
    /// </summary>
    /// <param name="offered">Whether a seat is held for the member.</param>
    /// <param name="invited">Whether the trainer invited them after the close.</param>
    /// <param name="action">What the button is called.</param>
    /// <param name="loss">What the member reads before confirming.</param>
    [Theory]
    [InlineData(false, false, "Leave the list", "You lose your place on this list and the priority it gives you")]
    [InlineData(true, false, "Decline the seat", "All your waiting list requests end, for every session of this training.")]
    [InlineData(true, true, "Decline the seat", "You lose this invitation. If you were waiting for a seat in this training, all your waiting list requests end too")]
    public async Task Leaving_SaysWhatIsLost_AndSendsNothingUntilConfirmed(
        bool offered, bool invited, string action, string loss)
    {
        _entry.ExpiresAt = offered ? _entry.ExpiresAt : null;
        _entry.LateInvitation = invited;
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-leave-list").TextContent.Trim().Should().Be(action);
        await page.InvokeAsync(() => page.Find(".th-leave-list").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain(loss));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().BeEmpty());
        page.FindAll(".th-leave-list").Should().ContainSingle();
        _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>
    /// Leaving a list ends that request alone. Declining a seat ends every request for the training, a late
    /// invitation too for whoever was waiting, and a remote one costs nothing else. Each confirmation says its own
    /// loss, in every language (ENR-61, WAI-14).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="offered">Whether a seat is held for the member.</param>
    /// <param name="invited">Whether the trainer invited them after the close.</param>
    /// <param name="remote">Whether the seat is remote.</param>
    /// <param name="loss">What the member reads before confirming.</param>
    [Theory]
    [InlineData("en", false, false, false, "You lose your place on this list and the priority it gives you for the next session of this training.")]
    [InlineData("fr", false, false, false, "Vous perdez votre place sur cette liste et la priorité qu’elle vous donne pour la prochaine session de cette formation.")]
    [InlineData("ru", false, false, false, "Вы потеряете место в этом списке и приоритет, который оно даёт на следующую сессию этого тренинга.")]
    [InlineData("en", true, false, false, "All your waiting list requests end, for every session of this training. To wait again, you must join a new waiting list.")]
    [InlineData("fr", true, false, false, "Toutes vos demandes en liste d’attente prennent fin, pour toutes les sessions de cette formation. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente.")]
    [InlineData("ru", true, false, false, "Все ваши заявки в списках ожидания всех сессий этого тренинга утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания.")]
    [InlineData("en", true, true, false, "You lose this invitation. If you were waiting for a seat in this training, all your waiting list requests end too, for every session of it. To wait again, you must join a new waiting list.")]
    [InlineData("fr", true, true, false, "Vous perdez cette invitation. Si vous attendiez une place dans cette formation, toutes vos demandes en liste d’attente prennent fin aussi, pour toutes ses sessions. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente.")]
    [InlineData("ru", true, true, false, "Вы потеряете это приглашение. Если вы ждали место на этом тренинге, все ваши заявки в списках ожидания всех его сессий тоже утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания.")]
    [InlineData("en", true, true, true, "You lose this invitation.")]
    [InlineData("fr", true, true, true, "Vous perdez cette invitation.")]
    [InlineData("ru", true, true, true, "Вы потеряете это приглашение.")]
    public void TheConfirmation_SaysWhichRequestsEnd(string culture, bool offered, bool invited, bool remote, string loss)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var dialogs = new Mock<IDialogService>();
            Services.AddSingleton(dialogs.Object);
            _entry.ExpiresAt = offered ? _entry.ExpiresAt : null;
            _entry.LateInvitation = invited;
            _entry.Remote = remote;
            var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

            page.Find(".th-leave-list").Click();

            page.WaitForAssertion(() => dialogs.Verify(service => service.ShowMessageBoxAsync(
                It.IsAny<string>(), loss, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<DialogOptions>()), Times.Once));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// Once a seat is declined, or its deadline passed and the member checks again, the page shows nothing left
    /// of it without being reloaded, from the link of the email too (WAI-14).
    /// </summary>
    /// <param name="declined">Whether the member declined, or let the deadline pass.</param>
    /// <param name="link">Whether they came from the email.</param>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task AnOrdinarySeatDeclinedOrLapsed_LeavesNothingOnThePage(bool declined, bool link)
    {
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry).ThrowsAsync(ApiExceptions.NotFound());
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters
            .Add(component => component.TrainingSessionId, _session)
            .Add(component => component.WaitingEntryId, link ? _entry.Id : null));

        if (declined)
        {
            await LeaveAsync(page, dialogs, "Decline the seat");
            page.WaitForAssertion(() => _client.Verify(client => client.LeaveWaitingListAsync(_session, _entry.Id), Times.Once));
        }
        else
        {
            page.Find(".th-waiting-refresh").Click();
        }

        if (link)
        {
            // The router answers the navigation the page asked for.
            page.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith($"/waiting-list/{_session}"));
            page.Render(parameters => parameters.Add(component => component.WaitingEntryId, null));
        }

        page.WaitForAssertion(() => page.FindAll(".th-waiting-none, .th-join-list").Should().HaveCount(2));
        page.FindAll(".th-offer-deadline, .th-offer-cost, .th-accept-offer, .th-leave-list, .th-waiting-status, .th-waiting-notice").Should().BeEmpty();
    }

    /// <summary>
    /// A request that ended while its page stayed open, because the member declined a seat in another session,
    /// is already left: the page says that there is none, not that something failed (WAI-14).
    /// </summary>
    /// <param name="justBefore">Whether it ended before the last read, or between that read and the request to leave.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingARequestAlreadyEndedElsewhere_ShowsThatNoneIsLeft(bool justBefore)
    {
        _entry.ExpiresAt = null;
        var reads = _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry);
        _ = justBefore ? reads : reads.ReturnsAsync(_entry);
        reads.ThrowsAsync(ApiExceptions.NotFound());
        _client.Setup(client => client.LeaveWaitingListAsync(_session, _entry.Id)).ThrowsAsync(ApiExceptions.Refused(404, "Not Found"));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        await LeaveAsync(page, dialogs, "Leave the list");

        page.WaitForAssertion(() => page.FindAll(".th-waiting-none, .th-join-list").Should().HaveCount(2));
        page.FindAll(".th-waiting-notice, .th-waiting-status, .th-leave-list").Should().BeEmpty();
        _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), justBefore ? Times.Never : Times.Once);
    }

    /// <summary>
    /// A seat offered while the page or its question was open changes what leaving costs. Nothing is sent on the
    /// former question: the page shows the offer and asks again with the loss of that offer (WAI-16).
    /// </summary>
    /// <param name="dialogOpen">Whether the seat is offered while the question is open, or before it.</param>
    /// <param name="offer">Which kind of seat is offered.</param>
    /// <param name="loss">What the second question says.</param>
    [Theory]
    [InlineData(false, "ordinary", "All your waiting list requests end, for every session of this training.")]
    [InlineData(true, "ordinary", "All your waiting list requests end, for every session of this training.")]
    [InlineData(true, "late", "You lose this invitation. If you were waiting for a seat in this training,")]
    public async Task LeavingOnceASeatIsOffered_ShowsTheOffer_AndAsksAgain(bool dialogOpen, string offer, string loss)
    {
        var (page, dialogs, offered) = StillWaiting(offer == "late");
        var read = new TaskCompletionSource<WaitingEntryHttpResponse>();
        if (!dialogOpen)
        {
            OfferASeat();
        }

        await page.InvokeAsync(() => page.Find(".th-leave-list").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("You lose your place on this list"));
        if (dialogOpen)
        {
            OfferASeat();
        }

        Answer(dialogs, "Leave the list");
        page.WaitForAssertion(() => page.FindComponents<MudProgressLinear>().Should().ContainSingle());
        page.FindAll(".th-leave-list").Should().BeEmpty("nothing can be asked twice while the page checks");
        await page.InvokeAsync(() => read.SetResult(offered));

        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain(loss).And.NotContain("You lose your place on this list"));
        page.FindAll(".th-offer-deadline, .th-offer-cost, .th-accept-offer").Should().HaveCount(3, "the offer is read behind the question");
        page.Find(".th-leave-list").TextContent.Trim().Should().Be("Decline the seat");
        _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);

        Answer(dialogs, "Decline the seat");

        page.WaitForAssertion(() => _client.Verify(client => client.LeaveWaitingListAsync(_session, _entry.Id), Times.Once));

        void OfferASeat() => _client.Setup(client => client.GetWaitingEntryAsync(_session)).Returns(read.Task);
    }

    /// <summary>Backing out of the second question sends nothing and keeps the offer, still to be accepted (WAI-16).</summary>
    [Fact]
    public async Task BackingOutOnceASeatIsOffered_KeepsTheOffer()
    {
        var (page, dialogs, offered) = StillWaiting();
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(offered);

        await LeaveAsync(page, dialogs, "Leave the list");
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("All your waiting list requests end"));
        Answer(dialogs, "Cancel");

        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().BeEmpty());
        page.FindAll(".th-offer-deadline, .th-accept-offer, .th-leave-list").Should().HaveCount(3);
        page.FindAll(".th-waiting-notice").Should().BeEmpty();
        _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>When the page cannot check whether a seat was offered, it sends nothing and says that it failed (WAI-16).</summary>
    [Fact]
    public async Task LeavingWithoutBeingAbleToCheck_SendsNothing()
    {
        var (page, dialogs, _) = StillWaiting();
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.Unreachable());

        await LeaveAsync(page, dialogs, "Leave the list");

        page.WaitForAssertion(() => page.Find("[role=alert] .th-waiting-notice").TextContent.Trim()
            .Should().Be("Unable to update the waiting list. Try again."));
        page.FindAll(".th-waiting-none, .th-join-list").Should().BeEmpty();
        dialogs.FindAll(".mud-dialog").Should().BeEmpty();
        _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>Leaving a list where no seat was offered asks once, and a seat already shown is declined in one question too.</summary>
    /// <param name="offered">Whether the page already showed the offer.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeavingWhatThePageShows_AsksOnce(bool offered)
    {
        _entry.ExpiresAt = offered ? _entry.ExpiresAt : null;
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));
        _client.Setup(client => client.LeaveWaitingListAsync(_session, _entry.Id)).Returns(() =>
        {
            _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.NotFound());
            return Task.CompletedTask;
        });

        await LeaveAsync(page, dialogs, offered ? "Decline the seat" : "Leave the list");

        page.WaitForAssertion(() => page.FindAll(".th-waiting-none, .th-join-list").Should().HaveCount(2));
        dialogs.FindAll(".mud-dialog").Should().BeEmpty();
        _client.Verify(client => client.LeaveWaitingListAsync(_session, _entry.Id), Times.Once);
    }

    /// <summary>
    /// A request made again in another tab is not the one the member agreed to leave: nothing is sent, and the
    /// page shows it.
    /// </summary>
    [Fact]
    public async Task LeavingARequestReplacedMeanwhile_SendsNothing()
    {
        var (page, dialogs, _) = StillWaiting();
        _client.Setup(client => client.GetWaitingEntryAsync(_session))
            .ReturnsAsync(new WaitingEntryHttpResponse { Id = Guid.CreateVersion7(), Occurrences = _entry.Occurrences });

        await LeaveAsync(page, dialogs, "Leave the list");

        page.WaitForAssertion(() => _client.Verify(client => client.GetWaitingEntryAsync(_session), Times.Exactly(2)));
        page.WaitForAssertion(() => page.FindAll(".th-waiting-status, .th-leave-list").Should().HaveCount(2));
        _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>
    /// A member with another class at those hours reads why the seat cannot be taken, and keeps the
    /// offer until its deadline: they may free themselves and accept again (WAI-13).
    /// </summary>
    [Fact]
    public void AnotherClassAtThoseHours_IsRefused_AndTheOfferStays()
    {
        var conflict = $"You already have a commitment during this time — {SessionTimes.Day(_entry.Occurrences[0].StartsAt)}, 10:00 – 14:00.";
        _client.SetupSequence(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, null))
            .ThrowsAsync(ApiExceptions.CommitmentConflict(
                "You already have a commitment during this time (UTC) — 2027-04-03T08:00Z/2027-04-03T12:00Z."))
            .ReturnsAsync(Guid.CreateVersion7());
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Trim().Should().Be(conflict));
        page.Find(".th-offer-deadline").TextContent.Should().Contain("10:15");
        _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);

        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => _client.Verify(
            client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, null, null), Times.Exactly(2)));
    }

    /// <summary>
    /// A seat held before the opening shows the dates, the place, the price and the deadline, says when
    /// enrollment opens to everybody and what silence costs, in every language (WAI-13).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="offer">How the opening and the end of the requests are worded.</param>
    [Theory]
    [InlineData("en", "Enrollment opens to everybody on {0} at {1} (Brussels time). If you decline or do not answer in time, all your waiting list requests end, for every session of this training. To wait again, you must join a new waiting list.")]
    [InlineData("fr", "Les inscriptions ouvrent à tout le monde le {0} à {1} (heure de Bruxelles). Si vous déclinez ou ne répondez pas à temps, toutes vos demandes en liste d’attente prennent fin, pour toutes les sessions de cette formation. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente.")]
    [InlineData("ru", "Открытие записи для всех: {0} в {1} (брюссельское время). Если вы откажетесь или не ответите вовремя, все ваши заявки в списках ожидания всех сессий этого тренинга утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания.")]
    public void ASeatHeldBeforeTheOpening_SaysWhenItOpensToEverybody(string culture, string offer)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var opening = HeldBeforeTheOpening();

            var page = Render<WaitingList>(parameters => parameters
                .Add(component => component.TrainingSessionId, _session)
                .Add(component => component.WaitingEntryId, _entry.Id));

            page.Find(".th-priority-offer").TextContent.Trim().Should().Be(
                string.Format(CultureInfo.InvariantCulture, offer, SessionTimes.Day(opening), SessionTimes.Time(opening)));
            page.Find(".th-offer-deadline").TextContent.Should().Contain("10:15");
            page.Find(".th-waiting-place").TextContent.Trim().Should().Be("Residence Palace, Brussels");
            page.FindAll(".th-waiting-occurrence, .th-accept-offer, .th-leave-list").Should().HaveCount(3);
            page.FindAll(".th-offer-cost").Should().BeEmpty("the cost of silence is already told");
            page.Markup.Should().Contain("544.50");
            page.Find(".th-waiting-training").GetAttribute("href").Should().Be($"/catalog/{_entry.TrainingId}");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A seat offered once enrollment is open says that declining or three days of silence end every request of
    /// the member for the training, in every language, and nothing of an opening. An offer cut short by the close
    /// keeps them (WAI-07, WAI-14, WAI-15).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="cost">How the end of the requests is worded.</param>
    [Theory]
    [InlineData("en", "If you decline, all your waiting list requests end, for every session of this training. To wait again, you must join a new waiting list. Three days without an answer have the same effect, unless enrollment closes first.")]
    [InlineData("fr", "Si vous déclinez, toutes vos demandes en liste d’attente prennent fin, pour toutes les sessions de cette formation. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente. Trois jours sans réponse ont le même effet, sauf si les inscriptions ferment avant.")]
    [InlineData("ru", "Если вы откажетесь, все ваши заявки в списках ожидания всех сессий этого тренинга утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания. Три дня без ответа приведут к тому же, если запись не закроется раньше.")]
    public void AnOrdinaryOffer_SaysWhatSilenceCosts(string culture, string cost)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

            page.Find(".th-offer-cost").TextContent.Trim().Should().Be(cost);
            page.FindAll(".th-priority-offer, .th-priority-kept, .th-waiting-place").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// An onsite invitation after the close costs a member who was waiting for the training all their requests,
    /// and may reach one who never waited: it says both, in every language (ENR-61, WAI-14).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="cost">What declining or silence costs.</param>
    [Theory]
    [InlineData("en", "If you decline or do not answer in time, you lose this invitation. If you were waiting for a seat in this training, all your waiting list requests end too, for every session of it. To wait again, you must join a new waiting list.")]
    [InlineData("fr", "Si vous déclinez ou ne répondez pas à temps, vous perdez cette invitation. Si vous attendiez une place dans cette formation, toutes vos demandes en liste d’attente prennent fin aussi, pour toutes ses sessions. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente.")]
    [InlineData("ru", "Если вы откажетесь или не ответите вовремя, вы потеряете это приглашение. Если вы ждали место на этом тренинге, все ваши заявки в списках ожидания всех его сессий тоже утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания.")]
    public void ALateInvitation_SaysWhatItCostsWhoeverWasWaiting(string culture, string cost)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            _entry.LateInvitation = true;

            var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

            page.Find(".th-offer-cost").TextContent.Trim().Should().Be(cost);
            page.FindAll(".th-priority-offer").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// The deadline reads as the other dates do, in every language. Its seconds are left out, so the time shown
    /// is never later than the real one (WAI-09).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="deadline">How the deadline is worded.</param>
    [Theory]
    [InlineData("en", "Your seat is reserved. Accept before Friday, April 2, 2027 at 10:15 AM (Brussels time).")]
    [InlineData("fr", "Votre place est réservée. Acceptez avant le vendredi 2 avril 2027 à 10:15 (heure de Bruxelles).")]
    [InlineData("ru", "Место зарезервировано. Крайний срок ответа: пятница, 2 апреля 2027 г. в 10:15 (брюссельское время).")]
    public void TheDeadline_ReadsAsADayAndATime(string culture, string deadline)
    {
        var format = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

            page.Find(".th-offer-deadline").TextContent.Trim().Replace('\u202f', ' ').Replace('\u00a0', ' ').Should().Be(deadline);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
            CultureInfo.CurrentCulture = format;
        }
    }

    /// <summary>When the clocks go back, 02:30 happens twice, so the deadline says which one it is.</summary>
    /// <param name="hour">The hour of the deadline, in UTC.</param>
    /// <param name="time">The time the member reads.</param>
    [Theory]
    [InlineData(0, "02:30 +02:00")]
    [InlineData(1, "02:30 +01:00")]
    [InlineData(2, "03:30 (")]
    public void ADeadlineInTheHourThatHappensTwice_SaysWhichOne(int hour, string time)
    {
        _entry.ExpiresAt = new DateTimeOffset(2027, 10, 31, hour, 30, 33, TimeSpan.Zero);

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-offer-deadline").TextContent.Should().Contain(time);
    }

    /// <summary>
    /// The page names the training of the request, whatever became of it: a seat offered, a request still
    /// waiting or a priority kept.
    /// </summary>
    /// <param name="situation">What became of the request.</param>
    [Theory]
    [InlineData("offered")]
    [InlineData("waiting")]
    [InlineData("kept")]
    public void ThePage_NamesTheTraining(string situation)
    {
        _entry.TrainingId = Guid.CreateVersion7();
        _ = situation == "kept" ? PriorityKept() : default;
        _entry.ExpiresAt = situation == "offered" ? _entry.ExpiresAt : null;
        _catalog.Setup(client => client.GetOfferedTrainingAsync(_entry.TrainingId))
            .ReturnsAsync(new CatalogTrainingDetailHttpResponse { Title = "C# basics" });

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.WaitForAssertion(() => page.Find(".th-waiting-title").TextContent.Trim().Should().Be("C# basics"));
    }

    /// <summary>
    /// A title that cannot be read, or not yet, takes nothing away: the member still reads the offer and
    /// answers it.
    /// </summary>
    /// <param name="failed">Whether the read failed, or has not answered.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATitleNotRead_NeverHidesTheOffer(bool failed)
    {
        HeldBeforeTheOpening();
        _catalog.Setup(client => client.GetOfferedTrainingAsync(_entry.TrainingId)).Returns(failed
            ? Task.FromException<CatalogTrainingDetailHttpResponse>(ApiExceptions.NotFound())
            : new TaskCompletionSource<CatalogTrainingDetailHttpResponse>().Task);
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        _catalog.Verify(client => client.GetOfferedTrainingAsync(_entry.TrainingId), Times.Once);
        page.FindAll(".th-waiting-title, .th-waiting-notice").Should().BeEmpty();
        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => _client.Verify(
            client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "first", null), Times.Once));
    }

    /// <summary>The title of one training never stays above the request for another, even when it arrives last.</summary>
    [Fact]
    public async Task ATitleArrivingLate_NeverNamesAnotherTraining()
    {
        HeldBeforeTheOpening();
        var late = new TaskCompletionSource<CatalogTrainingDetailHttpResponse>();
        _catalog.Setup(client => client.GetOfferedTrainingAsync(_entry.TrainingId)).Returns(late.Task);
        var other = new WaitingEntryHttpResponse { Id = Guid.CreateVersion7(), TrainingId = Guid.CreateVersion7(), Occurrences = [] };
        var elsewhere = Guid.CreateVersion7();
        _client.Setup(client => client.GetWaitingEntryAsync(elsewhere)).ReturnsAsync(other);
        _catalog.Setup(client => client.GetOfferedTrainingAsync(other.TrainingId))
            .ReturnsAsync(new CatalogTrainingDetailHttpResponse { Title = "Advanced C#" });
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Render(parameters => parameters.Add(component => component.TrainingSessionId, elsewhere));
        page.WaitForAssertion(() => page.Find(".th-waiting-title").TextContent.Trim().Should().Be("Advanced C#"));
        await page.InvokeAsync(() => late.SetResult(new CatalogTrainingDetailHttpResponse { Title = "C# basics" }));

        page.Find(".th-waiting-title").TextContent.Trim().Should().Be("Advanced C#");
    }

    /// <summary>
    /// The link of the email outlives its seat. Whether the member declined, let it lapse or accepted it, they
    /// read words that hold and find their enrollments, before and after checking again, in every language.
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="gone">What the link says.</param>
    /// <param name="none">What is said of the request.</param>
    [Theory]
    [InlineData("en", "This invitation is no longer open: it was answered, it expired or it was withdrawn.",
        "You have no request for this session. If you accepted an invitation, your seat is in My enrollments.")]
    [InlineData("fr", "Cette invitation n’est plus ouverte : elle a reçu une réponse, a expiré ou a été retirée.",
        "Vous n’avez pas de demande pour cette session. Si vous avez accepté une invitation, votre place se trouve dans Mes inscriptions.")]
    [InlineData("ru", "Это приглашение больше не действует: на него уже ответили, его срок истёк или оно было отозвано.",
        "У вас нет заявки на эту сессию. Если вы приняли приглашение, ваше место — в разделе «Мои записи».")]
    public void FromTheEmail_OnceTheSeatIsGone_TheWordsHoldInEveryCase(string culture, string gone, string none)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.EnrollmentNotOpen());
            var page = Render<WaitingList>(parameters => parameters
                .Add(component => component.TrainingSessionId, _session)
                .Add(component => component.WaitingEntryId, _entry.Id));

            page.Find(".th-waiting-notice").TextContent.Trim().Should().Be(gone);
            Leads();

            page.Find(".th-waiting-refresh").Click();
            page.Render(parameters => parameters.Add(component => component.WaitingEntryId, null));

            page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Trim().Should().Be("Enrollment has not opened yet."));
            Leads();

            void Leads()
            {
                page.Find(".th-waiting-none").TextContent.Trim().Should().Be(none);
                page.Find(".th-waiting-enrollments").GetAttribute("href").Should().Be("/account/enrollments");
                page.Find(".th-waiting-catalog").GetAttribute("href").Should().Be("/catalog", "nothing names the training anymore");
                page.FindAll(".th-join-list").Should().BeEmpty();
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A member who accepted a seat while enrollment is open, then checks again, reads where their seat is
    /// beside the list they could join.
    /// </summary>
    [Fact]
    public void WithoutARequest_TheEnrollmentsAreOneClickAway_BesideTheListToJoin()
    {
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.NotFound());

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-join-list, .th-waiting-none, .th-waiting-enrollments").Should().HaveCount(3);
    }

    /// <summary>After declining from the email, the training is still one click away, beside the enrollments.</summary>
    [Fact]
    public async Task DecliningFromTheEmail_LeadsToTheTrainingAndTheEnrollments()
    {
        HeldBeforeTheOpening();
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters
            .Add(component => component.TrainingSessionId, _session)
            .Add(component => component.WaitingEntryId, _entry.Id));
        page.FindAll(".th-waiting-enrollments, .th-waiting-none").Should().BeEmpty("the seat is still theirs to take");

        await LeaveAsync(page, dialogs, "Decline the seat");

        page.WaitForAssertion(() => page.FindAll(".th-waiting-enrollments").Should().ContainSingle());
        page.Find(".th-waiting-training").GetAttribute("href").Should().Be($"/catalog/{_entry.TrainingId}");
        page.FindAll(".th-waiting-catalog").Should().BeEmpty();
    }

    /// <summary>A request that could not be read is not said to be missing.</summary>
    [Fact]
    public void ARequestNotRead_IsNotSaidToBeMissing()
    {
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(ApiExceptions.Unreachable());

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-waiting-none, .th-join-list").Should().BeEmpty();
        page.FindAll(".th-waiting-enrollments").Should().ContainSingle();
    }

    /// <summary>
    /// What the page says is announced: at once when something failed, politely otherwise. The two regions are
    /// there from the start, because a region that arrives with its text is often not read.
    /// </summary>
    /// <param name="failed">Whether the request could not be read.</param>
    /// <param name="role">The region that carries the sentence.</param>
    [Theory]
    [InlineData(true, "alert")]
    [InlineData(false, "status")]
    public void TheNotice_IsAnnounced(bool failed, string role)
    {
        var answer = new TaskCompletionSource<WaitingEntryHttpResponse>();
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).Returns(answer.Task);
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));
        page.FindAll("[role=status], [role=alert]").Should().HaveCount(2);

        answer.SetException(failed ? ApiExceptions.Unreachable() : ApiExceptions.EnrollmentClosed());

        page.WaitForAssertion(() => page.FindAll(".th-waiting-notice").Should().ContainSingle());
        page.Find($"[role={role}] .th-waiting-notice").TextContent.Trim().Should().NotBeEmpty();
    }

    /// <summary>Every button of the page shows the keyboard focus in brass, as elsewhere.</summary>
    [Fact]
    public void EveryButton_ShowsTheKeyboardFocus()
    {
        HeldBeforeTheOpening();

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".mud-button-root").Should().HaveCountGreaterThan(3)
            .And.HaveSameCount(page.FindAll(".th-waiting-page .mud-button-root"));
        Stylesheet.HasABrassFocus(".th-waiting-page .mud-button-root").Should().BeTrue();
    }

    /// <summary>
    /// A remote seat is on no waiting list, and is never offered to a member who waits for the room, so it says
    /// nothing of a request (ENR-61, WAI-01).
    /// </summary>
    /// <param name="late">Whether the trainer invited the member after the close.</param>
    /// <param name="remote">Whether the seat is remote.</param>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void ARemoteInvitation_SaysNothingOfARequest(bool late, bool remote)
    {
        _entry.LateInvitation = late;
        _entry.Remote = remote;

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-offer-deadline").Should().ContainSingle();
        page.FindAll(".th-offer-cost, .th-priority-offer").Should().BeEmpty();
    }

    /// <summary>
    /// A class held elsewhere says so under its own date, beside the place of the session. A remote seat is
    /// in no place at all (SES-29).
    /// </summary>
    /// <param name="venue">What the other place is called, or none.</param>
    /// <param name="moved">How the other place reads.</param>
    [Theory]
    [InlineData("The Annex", "This class is held elsewhere: The Annex, Ghent")]
    [InlineData(null, "This class is held elsewhere: Ghent")]
    public void AMovedClass_SaysWhereItIsHeld(string? venue, string moved)
    {
        HeldBeforeTheOpening();
        var usual = _entry.Occurrences.Single();
        _entry.Occurrences = [usual, new() { StartsAt = usual.StartsAt.AddDays(7), EndsAt = usual.EndsAt.AddDays(7), MovedToCity = "Ghent", MovedToVenue = venue }];

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.FindAll(".th-waiting-occurrence").Should().HaveCount(2);
        page.Find(".th-waiting-moved").TextContent.Trim().Should().Be(moved);
        page.Find(".th-waiting-moved").PreviousElementSibling!.TextContent.Should().Contain(SessionTimes.Day(usual.StartsAt.AddDays(7)));

        _entry.Remote = true;
        _entry.LateInvitation = true;
        var remote = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        remote.FindAll(".th-waiting-occurrence").Should().HaveCount(2);
        remote.FindAll(".th-waiting-moved, .th-waiting-place").Should().BeEmpty();
    }

    /// <summary>
    /// When the seat held before the opening ended while the page stayed open, accepting or declining it says
    /// so, and never offers to join a list that is not open, even from the link of the email.
    /// </summary>
    /// <param name="accept">Whether the member accepts, or declines.</param>
    /// <param name="link">Whether they came from the email.</param>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AHeldSeatEndedMeanwhile_IsSaid_AndNothingIsJoined(bool accept, bool link)
    {
        HeldBeforeTheOpening();
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry).ThrowsAsync(ApiExceptions.NotFound());
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "first", null)).ThrowsAsync(ApiExceptions.NotFound());
        _client.Setup(client => client.LeaveWaitingListAsync(_session, _entry.Id)).ThrowsAsync(ApiExceptions.NotFound());
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters
            .Add(component => component.TrainingSessionId, _session)
            .Add(component => component.WaitingEntryId, link ? _entry.Id : null));

        if (accept)
        {
            page.Find(".th-accept-offer").Click();
        }
        else
        {
            await LeaveAsync(page, dialogs, "Decline the seat");
        }

        page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Trim()
            .Should().Be("The seat held for you and your priority for this training have ended."));
        page.Find(".th-waiting-notice").ClassList.Should().Contain("mud-alert-text-warning");
        page.FindAll(".th-join-list, .th-accept-offer, .th-leave-list").Should().BeEmpty();
        page.FindAll(".th-waiting-training").Should().ContainSingle();
    }

    /// <summary>Checking again after giving up a held seat, or once the priority kept has ended, joins nothing there.</summary>
    /// <param name="held">Whether a seat was held, or only the priority kept.</param>
    /// <param name="ended">What the member reads.</param>
    [Theory]
    [InlineData(true, "The seat held for you and your priority for this training have ended.")]
    [InlineData(false, "Your priority for this training has ended.")]
    public void CheckingOnceThePriorityEnded_OffersNoRequestThere(bool held, string ended)
    {
        _ = held ? HeldBeforeTheOpening() : PriorityKept();
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session))
            .ReturnsAsync(_entry).ThrowsAsync(ApiExceptions.NotFound()).ThrowsAsync(ApiExceptions.EnrollmentNotOpen());
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        for (var reads = 2; reads <= 3; reads++)
        {
            page.Find(".th-waiting-refresh").Click();

            page.WaitForAssertion(() => _client.Verify(client => client.GetWaitingEntryAsync(_session), Times.Exactly(reads)));
            page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Trim().Should().Be(ended));
            page.FindAll(".th-join-list").Should().BeEmpty();
        }
    }

    /// <summary>What ended in one session says nothing of another opened in the same page.</summary>
    [Fact]
    public void AnotherSession_IsReadAfresh()
    {
        PriorityKept();
        var other = Guid.CreateVersion7();
        _client.Setup(client => client.GetWaitingEntryAsync(other)).ThrowsAsync(ApiExceptions.NotFound());
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Render(parameters => parameters.Add(component => component.TrainingSessionId, other));

        page.WaitForAssertion(() => page.FindAll(".th-join-list").Should().ContainSingle());
        page.FindAll(".th-waiting-notice, .th-waiting-training").Should().BeEmpty();
    }

    /// <summary>
    /// Declining a seat whose session was canceled meanwhile says that the offer is gone, and shows the
    /// priority given back.
    /// </summary>
    [Fact]
    public async Task DecliningAfterACancellation_ShowsThePriorityGivenBack()
    {
        HeldBeforeTheOpening();
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry).ReturnsAsync(new WaitingEntryHttpResponse
        {
            Id = _entry.Id,
            TrainingId = _entry.TrainingId,
            PriorityUntil = new DateTimeOffset(2028, 3, 1, 8, 0, 0, TimeSpan.Zero),
            Occurrences = []
        });
        _client.Setup(client => client.LeaveWaitingListAsync(_session, _entry.Id)).ThrowsAsync(ApiExceptions.Refused(409, "Changed"));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        await LeaveAsync(page, dialogs, "Decline the seat");

        page.WaitForAssertion(() => page.FindAll(".th-priority-kept").Should().ContainSingle());
        page.Find(".th-waiting-notice").TextContent.Should().Contain("no longer open");
        page.FindAll(".th-join-list").Should().BeEmpty();
    }

    /// <summary>
    /// The confirmation closes on Escape, which sends nothing (ADR 0093), and says what declining a held
    /// seat costs, in every language.
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="loss">What the member reads.</param>
    [Theory]
    [InlineData("en", "All your waiting list requests end, for every session of this training. To wait again, you must join a new waiting list.")]
    [InlineData("fr", "Toutes vos demandes en liste d’attente prennent fin, pour toutes les sessions de cette formation. Pour attendre à nouveau une place, vous devrez rejoindre une nouvelle liste d’attente.")]
    [InlineData("ru", "Все ваши заявки в списках ожидания всех сессий этого тренинга утратят силу. Чтобы снова ждать место, нужно будет встать в новый список ожидания.")]
    public void DecliningAHeldSeat_SaysTheLoss_AndClosesOnEscape(string culture, string loss)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var dialogs = new Mock<IDialogService>();
            Services.AddSingleton(dialogs.Object);
            HeldBeforeTheOpening();
            var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

            page.Find(".th-leave-list").Click();

            page.WaitForAssertion(() => dialogs.Verify(service => service.ShowMessageBoxAsync(
                It.IsAny<string>(), loss, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.Is<DialogOptions>(options => options.CloseOnEscapeKey == true)), Times.Once));
            _client.Verify(client => client.LeaveWaitingListAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A seat accepted after the trainer changed the session is not taken: the member reads the new
    /// terms and clicks again, with their revision.
    /// </summary>
    [Fact]
    public void TheTermsChangedMeanwhile_AreShown_AndAnotherClickIsAsked()
    {
        HeldBeforeTheOpening();
        var changed = new WaitingEntryHttpResponse
        {
            Id = _entry.Id,
            TrainingId = _entry.TrainingId,
            ExpiresAt = _entry.ExpiresAt,
            OpensToEverybodyAt = _entry.OpensToEverybodyAt,
            OfferRevision = "second",
            City = "Ghent",
            AmountIncludingVat = 605,
            Occurrences = _entry.Occurrences
        };
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry).ReturnsAsync(changed);
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "first", null))
            .ThrowsAsync(ApiExceptions.OfferChanged());
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Should().Contain("The offer has changed."));
        page.Find(".th-waiting-place").TextContent.Trim().Should().Be("Ghent");
        page.Markup.Should().Contain("605.00").And.NotContain("544.50");
        _client.Verify(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "second", null), Times.Never);

        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => _client.Verify(
            client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "second", null), Times.Once));
    }

    /// <summary>
    /// Once their session has begun without them, a member reads until when they keep the priority,
    /// in every language, and no date or price of that session (WAI-14).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="kept">How the priority is worded.</param>
    [Theory]
    [InlineData("en", "You keep your priority for the next session of this training until {0} at {1} (Brussels time). We will email you if a seat is held for you.")]
    [InlineData("fr", "Vous gardez votre priorité pour la prochaine session de cette formation jusqu’au {0} à {1} (heure de Bruxelles). Nous vous écrirons si une place vous est réservée.")]
    [InlineData("ru", "Окончание вашего приоритета на следующую сессию этого тренинга: {0} в {1} (брюссельское время). Мы напишем вам, если для вас зарезервируют место.")]
    public void APriorityKept_SaysUntilWhen(string culture, string kept)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var until = PriorityKept();

            var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

            page.Find(".th-priority-kept").TextContent.Trim().Should().Be(
                string.Format(CultureInfo.InvariantCulture, kept, SessionTimes.Day(until), SessionTimes.Time(until)));
            page.FindAll(".th-leave-list, .th-waiting-training").Should().HaveCount(2);
            page.FindAll(".th-waiting-occurrence, .th-waiting-status, .th-accept-offer, .th-join-list").Should().BeEmpty();
            page.Markup.Should().NotContain("544.50");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A seat accepted on a page left open while the session was canceled is refused, and the member
    /// reads that their priority remains, even from the link of the email.
    /// </summary>
    [Fact]
    public void TheSessionCanceledMeanwhile_LeavesThePriority()
    {
        HeldBeforeTheOpening();
        var kept = new WaitingEntryHttpResponse
        {
            Id = Guid.CreateVersion7(),
            TrainingId = _entry.TrainingId,
            PriorityUntil = new DateTimeOffset(2028, 3, 1, 8, 0, 0, TimeSpan.Zero),
            Occurrences = []
        };
        _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry).ReturnsAsync(kept);
        _client.Setup(client => client.AcceptSeatOfferAsync(_session, _entry.Id, null, "first", null)).ThrowsAsync(ApiExceptions.NotFound());
        var page = Render<WaitingList>(parameters => parameters
            .Add(component => component.TrainingSessionId, _session)
            .Add(component => component.WaitingEntryId, _entry.Id));

        page.Find(".th-accept-offer").Click();

        page.WaitForAssertion(() => page.FindAll(".th-priority-kept").Should().ContainSingle());
        page.Find(".th-waiting-notice").TextContent.Should().Contain("no longer open");
        page.FindAll(".th-accept-offer, .th-join-list").Should().BeEmpty();
    }

    /// <summary>
    /// Giving up a seat held before the opening, or the priority of an earlier request, names that loss
    /// first. Then nothing is left to join there, and the training stays one click away.
    /// </summary>
    /// <param name="held">Whether a seat is held, or only the priority kept.</param>
    /// <param name="action">What the button is called.</param>
    /// <param name="loss">What the member reads before confirming.</param>
    /// <param name="ended">What they read afterward.</param>
    [Theory]
    [InlineData(true, "Decline the seat", "All your waiting list requests end, for every session of this training.", "The seat held for you and your priority for this training have ended.")]
    [InlineData(false, "Leave the list", "You lose your place on this list and the priority it gives you for the next session of this training.", "Your priority for this training has ended.")]
    public async Task GivingUpThePriority_IsConfirmed_ThenOffersNoRequestThere(bool held, string action, string loss, string ended)
    {
        _ = held ? HeldBeforeTheOpening() : PriorityKept();
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        await page.InvokeAsync(() => page.Find(".th-leave-list").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain(loss));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == action).Click();

        page.WaitForAssertion(() => page.Find(".th-waiting-notice").TextContent.Trim().Should().Be(ended));
        page.Find(".th-waiting-notice").ClassList.Should().Contain("mud-alert-text-info", "the member asked for it");
        page.FindAll(".th-join-list, .th-leave-list, .th-accept-offer, .th-priority-kept").Should().BeEmpty();
        page.Find(".th-waiting-training").GetAttribute("href").Should().Be($"/catalog/{_entry.TrainingId}");
        _client.Verify(client => client.LeaveWaitingListAsync(_session, _entry.Id), Times.Once);
        _client.Verify(client => client.GetWaitingEntryAsync(_session), Times.Exactly(held ? 1 : 2),
            "a request without an offer is read once more before it is left, and nothing is read afterward");
    }

    /// <summary>Declining a late invitation, or leaving a request kept at the close, leads to no new request.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingAfterTheClose_DoesNotOfferToJoinAgain(bool invited)
    {
        _entry.LateInvitation = invited;
        _entry.ExpiresAt = invited ? _entry.ExpiresAt : null;

        // Without an offer on the page, the request is read once more before it is left.
        var reads = _client.SetupSequence(client => client.GetWaitingEntryAsync(_session)).ReturnsAsync(_entry);
        _ = invited ? reads : reads.ReturnsAsync(_entry);
        reads.ThrowsAsync(ApiExceptions.EnrollmentClosed());
        var dialogs = Render<MudDialogProvider>();
        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        await page.InvokeAsync(() => page.Find(".th-leave-list").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog-actions button").Should().NotBeEmpty());
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == (invited ? "Decline the seat" : "Leave the list")).Click();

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

        page.Find(".th-offer-deadline").TextContent.Should().Contain("10:15");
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

    private void NothingToJoin(ApiException answer, string reason)
    {
        _client.Setup(client => client.GetWaitingEntryAsync(_session)).ThrowsAsync(answer);

        var page = Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session));

        page.Find(".th-waiting-notice").TextContent.Should().Contain(reason);
        page.FindAll(".th-join-list, .th-leave-list, .th-accept-offer").Should().BeEmpty();
    }

    private static async Task LeaveAsync(
        IRenderedComponent<WaitingList> page, IRenderedComponent<MudDialogProvider> dialogs, string action)
    {
        await page.InvokeAsync(() => page.Find(".th-leave-list").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog-actions button").Should().NotBeEmpty());
        Answer(dialogs, action);
    }

    private static void Answer(IRenderedComponent<MudDialogProvider> dialogs, string action) =>
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == action).Click();

    // A page opened before any seat was offered, and the same request once one is: it keeps its identifier.
    private (IRenderedComponent<WaitingList> Page, IRenderedComponent<MudDialogProvider> Dialogs, WaitingEntryHttpResponse Offered) StillWaiting(
        bool late = false)
    {
        var offered = new WaitingEntryHttpResponse
        {
            Id = _entry.Id,
            ExpiresAt = _entry.ExpiresAt,
            LateInvitation = late,
            Occurrences = _entry.Occurrences
        };
        _entry.ExpiresAt = null;
        var dialogs = Render<MudDialogProvider>();

        return (Render<WaitingList>(parameters => parameters.Add(component => component.TrainingSessionId, _session)), dialogs, offered);
    }

    private DateTimeOffset HeldBeforeTheOpening()
    {
        var opening = new DateTimeOffset(2027, 4, 3, 7, 0, 0, TimeSpan.Zero);
        _entry.TrainingId = Guid.CreateVersion7();
        _entry.OpensToEverybodyAt = opening;
        _entry.OfferRevision = "first";
        _entry.VenueName = "Residence Palace";
        _entry.City = "Brussels";
        return opening;
    }

    private DateTimeOffset PriorityKept()
    {
        var until = new DateTimeOffset(2028, 3, 1, 8, 0, 0, TimeSpan.Zero);
        _entry.TrainingId = Guid.CreateVersion7();
        _entry.ExpiresAt = null;
        _entry.PriorityUntil = until;
        return until;
    }
}
