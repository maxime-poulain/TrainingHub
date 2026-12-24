using System.Globalization;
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

/// <summary>
/// A missed class made up in another session, as the participant reads it on the enrollment that missed
/// it: asked for, confirmed, followed and given up, beside an absence that stays (ADR 0200).
/// </summary>
public sealed class MakeUpScreenTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _enrollments = new();
    private readonly Mock<IMakeUpClient> _makeUps = new();
    private readonly EnrollmentOccurrenceHttpResponse _missed = AClass(DateTimeOffset.UtcNow.AddDays(-10));
    private readonly EnrollmentHttpResponse _enrollment;

    /// <summary>One enrollment whose first class was missed.</summary>
    public MakeUpScreenTests()
    {
        _enrollment = AnEnrollment(_missed, AClass(DateTimeOffset.UtcNow.AddDays(4)));
        _enrollments.Setup(client => client.GetEnrollmentByIdAsync(_enrollment.Id)).ReturnsAsync(_enrollment);
        Services.AddSingleton(_enrollments.Object);
        Services.AddSingleton(_makeUps.Object);
    }

    /// <summary>ENR-74. Whether or not a class can be made up, the enrollment says that only a reported absence can.</summary>
    [Theory]
    [InlineData("en", true, "You can ask to make up a class only if you reported your absence before it began.")]
    [InlineData("fr", false, "Vous ne pouvez demander à rattraper une séance que si vous avez signalé votre absence avant son début.")]
    [InlineData("ru", false, "Попросить об отработке занятия можно, только если вы сообщили об отсутствии до его начала.")]
    public Task TheScreen_SaysThatOnlyAReportedAbsenceIsMadeUp(string culture, bool offered, string condition) => In(culture, () =>
    {
        if (offered)
        {
            MayBeMadeUp();
        }

        var page = Detail();

        page.Find(".th-make-up-reported-only").TextContent.Trim().Should().Be(condition);
        page.FindAll(".th-make-up-ask").Should().HaveCount(offered ? 1 : 0);

        return Task.CompletedTask;
    });

    /// <summary>ENR-74. The classes come soonest first, and the one chosen is sent as a wish and nothing more.</summary>
    [Theory]
    [InlineData("en", "Make up this class", "A request holds no place", "stays recorded as an absence", "Request sent. We will email you when the trainer answers.")]
    [InlineData("fr", "Rattraper cette séance", "Une demande ne réserve aucune place", "reste notée comme une absence", "Demande envoyée. Nous vous écrirons quand le formateur aura répondu.")]
    [InlineData("ru", "Отработать это занятие", "Запрос не закрепляет место", "останется отмеченным как отсутствие", "Запрос отправлен. Мы напишем вам, когда преподаватель ответит.")]
    public Task AWish_IsChosenAmongTheClasses_ThenSent(string culture, string action, string unheld, string stays, string sent) => In(culture, async () =>
    {
        var classes = new[] { AHost(5), AHost(9, "Remote", null) };
        MayBeMadeUp();
        Listing(1, 1, classes);

        var (page, dialogs) = await OpenAsync(".th-make-up-ask");
        page.Find(".th-make-up-ask").TextContent.Trim().Should().Be(action);
        page.Find(".th-make-up-ask-by").TextContent.Should().Contain(SessionTimes.Day(_enrollment.MakeUpOpportunities[0].ClosesAt));
        dialogs.Find(".th-make-up-notes").TextContent.Should().Contain(unheld).And.Contain(stays);
        dialogs.FindAll(".th-make-up-candidate").Select(choice => choice.TextContent).Should().SatisfyRespectively(
            first => first.Should().Contain(SessionTimes.Day(classes[0].StartsAt)).And.Contain("Brussels"),
            second => second.Should().Contain(SessionTimes.Day(classes[1].StartsAt)).And.NotContain("Brussels"));
        dialogs.FindAll(".th-make-up-candidate input")[1].Click();
        dialogs.Find(".th-make-up-send").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(sent));
        _makeUps.Verify(client => client.RequestMakeUpAsync(It.Is<RequestMakeUpHttpRequest>(request =>
            request.EnrollmentId == _enrollment.Id && request.TrainingOccurrenceId == _missed.Id
            && request.WishedClass!.TrainingSessionId == classes[1].TrainingSessionId
            && request.WishedClass.TrainingOccurrenceId == classes[1].TrainingOccurrenceId)), Times.Once);
        _enrollments.Verify(client => client.GetEnrollmentByIdAsync(_enrollment.Id), Times.Exactly(2));
    });

    /// <summary>Without a class to choose, the request leaves the choice to the trainer.</summary>
    [Fact]
    public async Task WithoutAClass_TheChoiceIsLeftToTheTrainer()
    {
        MayBeMadeUp();
        Listing(1, 1);

        var (_, dialogs) = await OpenAsync(".th-make-up-ask");
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-make-up-no-class").Should().ContainSingle());
        dialogs.Find(".th-make-up-send").Click();

        _makeUps.Verify(client => client.RequestMakeUpAsync(It.Is<RequestMakeUpHttpRequest>(request => request.WishedClass == null)), Times.Once);
    }

    /// <summary>A class wished for on the first page is still the one sent after reading the second.</summary>
    [Fact]
    public async Task AWish_SurvivesAnotherPage()
    {
        var wished = AHost(5);
        MayBeMadeUp();
        Listing(1, 2, wished);
        Listing(2, 2, AHost(30));

        var (_, dialogs) = await OpenAsync(".th-make-up-ask");
        dialogs.WaitForElement(".th-make-up-candidate input").Click();
        await GoToPageAsync(dialogs, 2);
        dialogs.WaitForAssertion(() => dialogs.Find(".th-make-up-candidate").TextContent.Should().NotContain(SessionTimes.Day(wished.StartsAt)));
        dialogs.Find(".th-make-up-send").Click();

        _makeUps.Verify(client => client.RequestMakeUpAsync(It.Is<RequestMakeUpHttpRequest>(request =>
            request.WishedClass!.TrainingOccurrenceId == wished.TrainingOccurrenceId)), Times.Once);
    }

    /// <summary>A page asked for first and answered last never replaces the one the member reads.</summary>
    [Fact]
    public async Task AnEarlierPageArrivingLast_IsIgnored()
    {
        var second = new TaskCompletionSource<PagedHttpResponseOfMakeUpClassHttpResponse>();
        var (soonest, late, last) = (AHost(5), AHost(20), AHost(40));
        MayBeMadeUp();
        Listing(1, 3, soonest);
        _makeUps.Setup(client => client.GetMakeUpClassesAsync(_enrollment.Id, _missed.Id, 2, null)).Returns(second.Task);
        Listing(3, 3, last);

        var (_, dialogs) = await OpenAsync(".th-make-up-ask");
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-make-up-candidate").Should().ContainSingle());
        var pages = dialogs.FindComponent<MudPagination>().Instance;
        var stale = dialogs.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(2));
        await dialogs.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(3));
        second.SetResult(APage(2, 3, late));
        await stale;

        dialogs.Find(".th-make-up-candidate").TextContent.Should().Contain(SessionTimes.Day(last.StartsAt));
    }

    /// <summary>Classes that cannot be read are asked for again, and never keep the member from asking.</summary>
    [Fact]
    public async Task ClassesThatCannotBeRead_CanBeRetried()
    {
        MayBeMadeUp();
        _makeUps.SetupSequence(client => client.GetMakeUpClassesAsync(_enrollment.Id, _missed.Id, 1, null))
            .ThrowsAsync(ApiExceptions.Unreachable()).ReturnsAsync(APage(1, 1, AHost(5)));

        var (_, dialogs) = await OpenAsync(".th-make-up-ask");
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-make-up-classes-failed").Should().ContainSingle());
        dialogs.Find(".th-make-up-send").HasAttribute("disabled").Should().BeFalse();
        dialogs.Find(".th-make-up-classes-retry").Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-make-up-candidate").Should().ContainSingle());
    }

    /// <summary>
    /// A class refused leaves the other choices. A request already open elsewhere, or an answer that never
    /// came, leaves nothing to send again: the page behind is read and the dialog only closes.
    /// </summary>
    [Theory]
    [InlineData(400, "Choose a class of the same training.", false)]
    [InlineData(409, "A make-up is already requested or booked for this class.", true)]
    [InlineData(0, "Your request may not have reached us.", true)]
    public async Task ARefusedRequest_IsReadInTheDialog(int status, string message, bool stale)
    {
        MayBeMadeUp();
        Listing(1, 1, AHost(5));
        _makeUps.Setup(client => client.RequestMakeUpAsync(It.IsAny<RequestMakeUpHttpRequest>()))
            .ThrowsAsync(status == 0 ? new HttpRequestException("lost") : ApiExceptions.RefusedWithDomainErrors(status, message));

        var (_, dialogs) = await OpenAsync(".th-make-up-ask");
        dialogs.Find(".th-make-up-send").Click();

        dialogs.WaitForAssertion(() => dialogs.Find(".th-make-up-error").TextContent.Should().Contain(message));
        dialogs.FindAll(".th-make-up-send").Should().HaveCount(stale ? 0 : 1);
        dialogs.FindAll(".th-make-up-stale").Should().HaveCount(stale ? 1 : 0);
        _enrollments.Verify(client => client.GetEnrollmentByIdAsync(_enrollment.Id), Times.Exactly(stale ? 2 : 1));
        dialogs.Find(".th-make-up-dismiss").Click();
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-make-up-dismiss").Should().BeEmpty());
        Shown().Should().BeEmpty();
    }

    /// <summary>ENR-81. Each state of a make-up is said in a sentence of its own, with only the choices the API leaves.</summary>
    [Theory]
    [InlineData("Requested", false, "Your trainer still has to answer", "Take the request back")]
    [InlineData("Requested", true, "can no longer make up for the one you missed", "Take the request back")]
    [InlineData("Proposed", false, "A place is held for you until you answer", "Give the class up")]
    [InlineData("Booked", false, "Your place is held for this class only", "Give the place back")]
    [InlineData("Refused", false, "no equivalent class to offer you", null)]
    [InlineData("Canceled", false, "You gave this make-up up", null)]
    [InlineData("Missed", false, "the missed one is not made up", null)]
    [InlineData("Closed", false, "This request is closed", null)]
    public void EveryState_IsReadOnTheMissedClass(string status, bool reopened, string standing, string? cancel)
    {
        var makeUp = AMakeUp(status, AHost(5));
        makeUp.Reopened = reopened;
        makeUp.CanCancel = cancel is not null;
        _enrollment.MakeUps = [makeUp];

        var page = Detail();

        var missed = page.Find(".th-missed-class");
        missed.QuerySelector(".th-day .th-visually-hidden")!.TextContent.Should().Be(SessionTimes.Day(_missed.StartsAt));
        missed.TextContent.Should().Contain("Marked absent");
        missed.QuerySelector(".th-make-up-standing")!.TextContent.Should().Contain(standing);
        missed.QuerySelector(".th-make-up-cancel")?.TextContent.Trim().Should().Be(cancel);
        (missed.QuerySelector(".th-make-up-cancel") is null).Should().Be(cancel is null);
        missed.QuerySelectorAll(".th-make-up-confirm").Should().HaveCount(status == "Proposed" ? 1 : 0);
        missed.QuerySelectorAll(".th-make-up-lost").Should().HaveCount(reopened ? 1 : 0);
        missed.QuerySelectorAll(".th-make-up-ask").Should().BeEmpty();
    }

    /// <summary>
    /// ENR-103. The class of a request open again was canceled, moved too far, or is one they attend since they enrolled in
    /// its session. The same sentence is true of all three, and does not strike a class they may attend.
    /// </summary>
    [Theory]
    [InlineData("en", "No longer a make-up class: ")]
    [InlineData("fr", "N’est plus une séance de rattrapage : ")]
    [InlineData("ru", "Больше не занятие для отработки: ")]
    public Task TheClassOfAReopenedRequest_IsNoLongerAMakeUp_WhateverBecameOfIt(string culture, string sentence) => In(culture, () =>
    {
        var reopened = AMakeUp("Requested", AHost(5));
        reopened.Reopened = true;
        _enrollment.MakeUps = [reopened];

        var named = Detail().Find(".th-make-up-lost");

        named.TextContent.Trim().Should().StartWith(sentence).And.Contain(SessionTimes.Day(reopened.Class!.StartsAt));
        named.ClassList.Should().NotContain("th-reschedule-previous");

        return Task.CompletedTask;
    });

    /// <summary>
    /// ENR-77. A proposal nobody confirmed in time says so, and that the trainer may propose again. It is never shown
    /// as the class the participant asked about.
    /// </summary>
    [Theory]
    [InlineData("en", "Class being considered", "The time to confirm has passed and the place was released. While proposals remain, your trainer can propose a class again.")]
    [InlineData("fr", "Séance envisagée", "Le délai pour confirmer est dépassé et la place a été libérée. Tant qu’il reste des propositions, votre formateur peut vous proposer une séance à nouveau.")]
    [InlineData("ru", "Рассматриваемое занятие", "Время для подтверждения истекло, и место освобождено. Пока предложения остаются, преподаватель может снова предложить занятие.")]
    public Task ALapsedProposal_SaysSo_AndIsNeverCalledAWish(string culture, string caption, string standing) => In(culture, () =>
    {
        var lapsed = AMakeUp("Requested", AHost(5));
        lapsed.ConfirmBy = DateTimeOffset.UtcNow.AddMinutes(-1);
        lapsed.CanCancel = true;
        _enrollment.MakeUps = [lapsed];

        var page = Detail();

        page.FindAll(".th-make-up-considered, .th-make-up-lost, .th-make-up-confirm, .th-make-up-confirm-by").Should().BeEmpty();
        page.Find(".th-make-up-standing").TextContent.Should().Be(standing);
        page.FindAll(".th-make-up-cancel").Should().ContainSingle();

        _enrollment.MakeUps = [AMakeUp("Requested", AHost(5))];
        var wish = Detail();
        wish.Find(".th-make-up-considered").TextContent.Should().Be(caption);
        wish.Find(".th-make-up-standing").TextContent.Should().NotBe(standing);

        return Task.CompletedTask;
    });

    /// <summary>ENR-77. Confirming is offered until the deadline and never from it on.</summary>
    [Theory]
    [InlineData(60, true, "A place is held for you until you answer")]
    [InlineData(-1, false, "The time to confirm has passed")]
    public void AProposal_IsConfirmedBeforeItsDeadlineOnly(int minutesLeft, bool offered, string standing)
    {
        var makeUp = AMakeUp("Proposed", AHost(5));
        makeUp.ConfirmBy = DateTimeOffset.UtcNow.AddMinutes(minutesLeft);
        _enrollment.MakeUps = [makeUp];

        var page = Detail();

        page.FindAll(".th-make-up-confirm").Should().HaveCount(offered ? 1 : 0);
        page.FindAll(".th-make-up-confirm-by").Should().HaveCount(offered ? 1 : 0);
        page.Find(".th-make-up-standing").TextContent.Should().Contain(standing);
    }

    /// <summary>ENR-83. A class postponed without a date is no appointment: nothing to confirm, and a place kept.</summary>
    [Theory]
    [InlineData("Proposed", "You can confirm once it has a new date", "Give the class up")]
    [InlineData("Booked", "Your place is kept until the new date is known", "Give the place back")]
    public void APostponedClass_IsNoAppointment(string status, string standing, string cancel)
    {
        var host = AHost(-1);
        host.AwaitsNewDate = true;
        var makeUp = AMakeUp(status, host);
        makeUp.CanCancel = true;
        _enrollment.MakeUps = [makeUp];

        var page = Detail();

        page.Find(".th-make-up-postponed").TextContent.Should().Contain("Was planned for");
        page.FindAll(".th-make-up-day, .th-make-up-confirm").Should().BeEmpty();
        page.Find(".th-make-up-standing").TextContent.Should().Contain(standing);
        page.Find(".th-make-up-cancel").TextContent.Trim().Should().Be(cancel);
    }

    /// <summary>ENR-81. A booked class shows its seat and its own way in, and stops being given back once it starts.</summary>
    [Fact]
    public void ABookedClass_ShowsItsSeatAndWayIn_UntilItStarts()
    {
        var remote = AMakeUp("Booked", AHost(5, "Hybrid"));
        remote.Seat = "Remote";
        remote.CanCancel = true;
        remote.Access = new SessionAccessHttpResponse { RemoteUrl = "https://example.test/guest", RemoteInstructions = "Join five minutes early." };
        var begun = AMakeUp("Booked", AHost(-0.01));
        begun.Seat = "Onsite";
        begun.CanCancel = true;
        begun.Access = new SessionAccessHttpResponse
        {
            VenueName = "Atrium",
            Street = "Rue Neuve 1",
            PostalCode = "1000",
            City = "Brussels",
            OnsiteInstructions = "Second floor."
        };
        remote.RequestedAt = begun.RequestedAt.AddHours(1);
        _enrollment.MakeUps = [begun, remote];

        var lines = Detail().FindAll(".th-make-up");

        lines[0].QuerySelector(".th-make-up-join")!.GetAttribute("href").Should().Be("https://example.test/guest");
        lines[0].QuerySelector(".th-make-up-access")!.TextContent.Should().Contain("Join five minutes early.");
        lines[0].QuerySelector(".th-make-up-place")!.TextContent.Should().Be("Remote");
        lines[0].QuerySelectorAll(".th-make-up-cancel").Should().ContainSingle();
        lines[1].QuerySelector(".th-make-up-address")!.TextContent.Should().Contain("Atrium").And.Contain("Rue Neuve 1");
        lines[1].QuerySelector(".th-make-up-access")!.TextContent.Should().Contain("Second floor.");
        lines[1].QuerySelectorAll(".th-make-up-cancel").Should().BeEmpty();
        lines[1].QuerySelector(".th-make-up-standing")!.TextContent.Should().Contain("This class has started");
    }

    /// <summary>ATT-35. The class made up leaves the absence in place, and one missed too can be asked for again.</summary>
    [Fact]
    public void AnAbsence_StaysBesideTheClassThatMadeItUp()
    {
        var attended = AMakeUp("Booked", AHost(-3));
        attended.Attended = true;
        attended.Class!.EndsAt = null;
        var elsewhere = AMakeUp("Missed", null);
        elsewhere.MissedOccurrenceId = Guid.CreateVersion7();
        _enrollment.MakeUps = [attended, elsewhere];
        _enrollment.MakeUpOpportunities =
        [
            new MakeUpOpportunityHttpResponse
            {
                TrainingOccurrenceId = elsewhere.MissedOccurrenceId, StartsAt = DateTimeOffset.UtcNow.AddDays(-5), ClosesAt = DateTimeOffset.UtcNow.AddDays(85)
            }
        ];

        var days = Detail().FindAll(".th-missed-class");

        days.Should().HaveCount(2);
        days[0].TextContent.Should().Contain("Marked absent").And.Contain("Made up").And.Contain("You attended this class");
        days[0].QuerySelector(".th-make-up-day")!.TextContent.Should().Contain(SessionTimes.Day(attended.Class.StartsAt));
        days[0].QuerySelectorAll(".th-make-up-ask").Should().BeEmpty();
        days[1].TextContent.Should().Contain("Missed class:").And.Contain("Missed too");
        days[1].QuerySelectorAll(".th-make-up-ask").Should().ContainSingle();
    }

    /// <summary>ENR-77. The start read goes with the seat chosen, and a short trip is accepted before the place is taken.</summary>
    [Fact]
    public async Task Confirming_SendsTheStartReadAndTheSeat_ThenTheTripAccepted()
    {
        var makeUp = AMakeUp("Proposed", AHost(5, "Hybrid"));
        _enrollment.MakeUps = [makeUp];
        _makeUps.Setup(client => client.ConfirmMakeUpAsync(makeUp.Id, It.Is<ConfirmMakeUpHttpRequest>(request => request.TravelAcknowledgment == null)))
            .ThrowsAsync(ApiExceptions.TravelWarning("trip"));

        var (page, dialogs) = await OpenAsync(".th-make-up-confirm");
        dialogs.Find(".th-make-up-deadline").TextContent.Should().Contain(SessionTimes.Day(makeUp.ConfirmBy!.Value));
        dialogs.Find(".th-make-up-notes").TextContent.Should().Contain("free").And.Contain("on its date only").And.Contain("stays recorded as an absence");
        dialogs.FindAll(".th-make-up-seats input")[1].Click();
        dialogs.Find(".th-make-up-confirm-place").Click();
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("15/60 min"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Accept and continue").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be("Your place is booked for this class."));
        _makeUps.Verify(client => client.ConfirmMakeUpAsync(makeUp.Id, It.Is<ConfirmMakeUpHttpRequest>(request =>
            request.ExpectedStart == makeUp.Class!.StartsAt && request.Seat == "Remote" && request.TravelAcknowledgment == "trip")), Times.Once);
    }

    /// <summary>
    /// ENR-79. A full room leaves the other seat to choose. A class moved, an offer expired or a lost
    /// connection leaves nothing to confirm there: the enrollment is read again behind the dialog.
    /// </summary>
    [Theory]
    [InlineData(400, "Every seat in the room is taken for that occurrence.", false)]
    [InlineData(409, "This request changed or was already answered. Review it again.", true)]
    [InlineData(409, "The time to confirm this class has passed. The trainer can propose it again.", true)]
    [InlineData(0, "Your confirmation may not have reached us.", true)]
    public async Task ARefusedConfirmation_SaysWhatRemainsPossible(int status, string message, bool stale)
    {
        var makeUp = AMakeUp("Proposed", AHost(5, "Hybrid"));
        _enrollment.MakeUps = [makeUp];
        _makeUps.Setup(client => client.ConfirmMakeUpAsync(makeUp.Id, It.IsAny<ConfirmMakeUpHttpRequest>()))
            .ThrowsAsync(status == 0 ? new HttpRequestException("lost") : ApiExceptions.RefusedWithDomainErrors(status, message));

        var (_, dialogs) = await OpenAsync(".th-make-up-confirm");
        dialogs.Find(".th-make-up-confirm-place").Click();

        dialogs.WaitForAssertion(() => dialogs.Find(".th-make-up-error").TextContent.Should().Contain(message));
        dialogs.FindAll(".th-make-up-confirm-place").Should().HaveCount(stale ? 0 : 1);
        _enrollments.Verify(client => client.GetEnrollmentByIdAsync(_enrollment.Id), Times.Exactly(stale ? 2 : 1));
        Shown().Should().BeEmpty();
    }

    /// <summary>ENR-102. The seat held is the one chosen first, even remote, and only the other one is still to be checked.</summary>
    [Fact]
    public async Task TheSeatHeld_IsChosenFirst()
    {
        var makeUp = AMakeUp("Proposed", AHost(5, "Hybrid"));
        makeUp.Seat = "Remote";
        _enrollment.MakeUps = [makeUp];

        var (_, dialogs) = await OpenAsync(".th-make-up-confirm");
        dialogs.Find(".th-make-up-notes").TextContent.Should().Contain("A place is held for you until then.").And.Contain("we check that a seat is still free");
        dialogs.Find(".th-make-up-confirm-place").Click();

        _makeUps.Verify(client => client.ConfirmMakeUpAsync(makeUp.Id, It.Is<ConfirmMakeUpHttpRequest>(request => request.Seat == "Remote")), Times.Once);
    }

    /// <summary>
    /// ENR-103. The missed class says how many proposals are left while one may still be asked for or answered, and that
    /// none is once three were used.
    /// </summary>
    [Theory]
    [InlineData("en", "Requested", 2, "Proposals left for this missed class: 2 of 3.")]
    [InlineData("en", "Booked", 1, "Proposals left for this missed class: 1 of 3.")]
    [InlineData("en", "Refused", 2, null)]
    [InlineData("en", "Closed", 0, "The three proposals of this missed class have been used, so it can no longer be made up.")]
    [InlineData("fr", "Proposed", 1, "Propositions restantes pour cette séance manquée : 1 sur 3.")]
    [InlineData("fr", "Canceled", 0, "Les trois propositions prévues pour cette séance manquée ont été utilisées : elle ne peut plus être rattrapée.")]
    [InlineData("ru", "Proposed", 1, "Осталось предложений для этого пропущенного занятия: 1 из 3.")]
    [InlineData("ru", "Missed", 0, "Все три предложения для этого пропущенного занятия использованы, отработать его больше нельзя.")]
    public Task AMissedClass_SaysHowManyProposalsAreLeft(string culture, string status, int left, string? told) => In(culture, () =>
    {
        var latest = AMakeUp(status, AHost(5));
        latest.ProposalsLeft = left;
        var earlier = AMakeUp("Refused", null);
        earlier.RequestedAt = latest.RequestedAt.AddDays(-1);
        _enrollment.MakeUps = [earlier, latest];

        Detail().FindAll(".th-make-up-proposals").Select(line => line.TextContent.Trim()).Should().Equal(told is null ? [] : [told]);

        MayBeMadeUp();
        var asked = Detail().FindAll(".th-make-up-proposals");
        asked.Should().HaveCount(1, "asking again needs a proposal left");

        latest.Attended = true;
        Detail().FindAll(".th-make-up-proposals").Should().BeEmpty();

        return Task.CompletedTask;
    });

    /// <summary>A class followed one way only asks nothing about the seat.</summary>
    [Fact]
    public async Task AClassWithOneKindOfSeat_AsksNoSeat()
    {
        var makeUp = AMakeUp("Proposed", AHost(5, "Remote", null));
        makeUp.Seat = "Remote";
        _enrollment.MakeUps = [makeUp];

        var (_, dialogs) = await OpenAsync(".th-make-up-confirm");
        dialogs.FindAll(".th-make-up-seats").Should().BeEmpty();
        dialogs.Find(".th-make-up-notes").TextContent.Should().Contain("A place is held for you until then.").And.NotContain("If you choose the other way");
        dialogs.Find(".th-make-up-confirm-place").Click();

        _makeUps.Verify(client => client.ConfirmMakeUpAsync(makeUp.Id, It.Is<ConfirmMakeUpHttpRequest>(request => request.Seat == "Remote")), Times.Once);
    }

    /// <summary>ENR-82, ENR-103. Giving up says what it costs, asks first, and reports a refusal as the API words it.</summary>
    [Theory]
    [InlineData("Requested", "Take the request back", "This uses no proposal.", 0, "Done. You will not attend a make-up class through this request.")]
    [InlineData("Proposed", "Give the class up", "unless the trainer has moved this class since or it currently has no date or no trainer.", 0, "Done. You will not attend a make-up class through this request.")]
    [InlineData("Booked", "Give the place back", "unless the make-up class currently has no date or no trainer.", 409, "This class has started. Its trainer records whether you attended.")]
    [InlineData("Booked", "Give the place back", "unless the make-up class currently has no date or no trainer.", 503, "Your change may not have reached us. Review the make-up below before trying again.")]
    public async Task GivingUp_AsksFirst_ThenSaysWhatBecameOfIt(string status, string action, string cost, int refusal, string told)
    {
        var makeUp = AMakeUp(status, AHost(5));
        makeUp.CanCancel = true;
        _enrollment.MakeUps = [makeUp];
        if (refusal != 0)
        {
            _makeUps.Setup(client => client.CancelMakeUpAsync(makeUp.Id)).ThrowsAsync(
                refusal == 503 ? ApiExceptions.Unreachable() : ApiExceptions.RefusedWithDomainErrors(refusal, told));
        }

        var (page, dialogs) = await OpenAsync(".th-make-up-cancel");
        dialogs.Markup.Should().Contain(cost);
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == action).Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(told));
        _makeUps.Verify(client => client.CancelMakeUpAsync(makeUp.Id), Times.Once);
        page.WaitForAssertion(() => _enrollments.Verify(client => client.GetEnrollmentByIdAsync(_enrollment.Id), Times.Exactly(2)));
    }

    /// <summary>ENR-82, ENR-103. A class without a date is given up for free, and the question says so without a condition.</summary>
    [Theory]
    [InlineData("en", "Proposed", "This uses no proposal, because the class has no date for now.", "unless")]
    [InlineData("en", "Booked", "This uses no proposal, because the class has no date for now.", "unless")]
    [InlineData("fr", "Proposed", "aucune proposition, car la séance n’a pas de date pour l’instant.", "sauf si")]
    [InlineData("ru", "Booked", "Предложение при этом не расходуется, потому что у занятия пока нет даты.", "если только")]
    public Task GivingUpAClassWithoutADate_IsPlainlyFree(string culture, string status, string free, string condition) => In(culture, async () =>
    {
        var host = AHost(5);
        host.AwaitsNewDate = true;
        var makeUp = AMakeUp(status, host);
        makeUp.CanCancel = true;
        _enrollment.MakeUps = [makeUp];

        var (_, dialogs) = await OpenAsync(".th-make-up-cancel");

        dialogs.Markup.Should().Contain(free).And.Contain(SessionTimes.Day(host.StartsAt)).And.NotContain(condition);
    });

    /// <summary>
    /// ENR-77, ENR-103. When the third proposal lapses, the request closes: the participant reads that time ran out, and
    /// that nothing is left to propose.
    /// </summary>
    [Theory]
    [InlineData("en", "The time to confirm the last proposal has passed and the place was released.", "The three proposals of this missed class have been used")]
    [InlineData("fr", "Le délai pour confirmer la dernière proposition est dépassé et la place a été libérée.", "Les trois propositions prévues")]
    [InlineData("ru", "Время для подтверждения последнего предложения истекло, и место освобождено.", "Все три предложения")]
    public Task TheThirdLapse_SaysThatTimeRanOut(string culture, string standing, string used) => In(culture, () =>
    {
        var closed = AMakeUp("Closed", AHost(5));
        closed.ConfirmBy = DateTimeOffset.UtcNow.AddMinutes(-1);
        closed.ProposalsLeft = 0;
        _enrollment.MakeUps = [closed];

        var page = Detail();

        page.Find(".th-make-up-standing").TextContent.Should().Be(standing);
        page.Find(".th-make-up-proposals").TextContent.Should().Contain(used);

        return Task.CompletedTask;
    });

    /// <summary>
    /// ENR-81. After each action the page behind the dialog reads the enrollment again and shows what became of it once
    /// that read answers, without anything else to click.
    /// </summary>
    [Theory]
    [InlineData("ask", "Requested", "Request sent. We will email you when the trainer answers.")]
    [InlineData("confirm", "Booked", "Your place is booked for this class.")]
    [InlineData("confirm too late", "Requested", null)]
    [InlineData("give up", "Canceled", "Done. You will not attend a make-up class through this request.")]
    public async Task ThePageBehind_ShowsTheNewState_OnceItIsRead(string action, string status, string? told)
    {
        var makeUp = AMakeUp("Proposed", AHost(5));
        makeUp.CanCancel = true;
        _enrollment.MakeUps = action == "ask" ? [] : [makeUp];
        MayBeMadeUp();
        Listing(1, 1);
        _makeUps.Setup(client => client.ConfirmMakeUpAsync(makeUp.Id, It.IsAny<ConfirmMakeUpHttpRequest>())).Returns(() => told is null
            ? Task.FromException(ApiExceptions.RefusedWithDomainErrors(409, "The time to confirm this class has passed."))
            : Task.CompletedTask);
        var reread = new TaskCompletionSource<EnrollmentHttpResponse>();
        _enrollments.SetupSequence(client => client.GetEnrollmentByIdAsync(_enrollment.Id)).ReturnsAsync(_enrollment).Returns(reread.Task);

        var (page, dialogs) = await OpenAsync(action switch { "ask" => ".th-make-up-ask", "give up" => ".th-make-up-cancel", _ => ".th-make-up-confirm" });
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == action switch
        {
            "ask" => "Send the request",
            "give up" => "Give the class up",
            _ => "Confirm my place"
        }).Click();
        page.WaitForAssertion(() => _enrollments.Verify(client => client.GetEnrollmentByIdAsync(_enrollment.Id), Times.Exactly(2)));
        page.WaitForAssertion(() => page.FindAll(".th-enrollments-loading").Should().ContainSingle("the state shown is no longer the current one"));
        var after = AnEnrollment(_missed);
        after.Id = _enrollment.Id;
        after.MakeUps = [AMakeUp(status, AHost(5))];
        await page.InvokeAsync(() => reread.SetResult(after));

        page.WaitForAssertion(() => page.FindAll($".th-make-up-{status}").Should().ContainSingle());
        page.FindAll(".th-make-up-confirm, .th-make-up-ask, .th-enrollments-loading").Should().BeEmpty();
        Shown().Select(shown => shown.Message).Should().Equal(told is null ? [] : [told]);
    }

    /// <summary>
    /// ENR-81. A refusal stands beside the buttons and is announced, so that it is read however long the choices above it are.
    /// </summary>
    [Theory]
    [InlineData(".th-make-up-ask", ".th-make-up-send", 400)]
    [InlineData(".th-make-up-ask", ".th-make-up-send", 409)]
    [InlineData(".th-make-up-confirm", ".th-make-up-confirm-place", 400)]
    [InlineData(".th-make-up-confirm", ".th-make-up-confirm-place", 409)]
    public async Task ARefusal_IsReadBesideTheButtons(string opens, string sends, int status)
    {
        var makeUp = AMakeUp("Proposed", AHost(5));
        _enrollment.MakeUps = opens == ".th-make-up-ask" ? [] : [makeUp];
        MayBeMadeUp();
        Listing(1, 1, AHost(5));
        var refusal = ApiExceptions.RefusedWithDomainErrors(status, "The reason.");
        _makeUps.Setup(client => client.RequestMakeUpAsync(It.IsAny<RequestMakeUpHttpRequest>())).ThrowsAsync(refusal);
        _makeUps.Setup(client => client.ConfirmMakeUpAsync(makeUp.Id, It.IsAny<ConfirmMakeUpHttpRequest>())).ThrowsAsync(refusal);

        var (_, dialogs) = await OpenAsync(opens);
        dialogs.FindAll("[role=alert]").Should().BeEmpty();
        dialogs.Find(sends).Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-make-up-error").Should().ContainSingle());
        var told = dialogs.Find(".mud-dialog-actions [role=alert]");
        told.QuerySelector(".th-make-up-error")!.TextContent.Should().Contain("The reason.");
        told.QuerySelectorAll(".th-make-up-stale").Should().HaveCount(status == 409 ? 1 : 0);
    }

    /// <summary>Backing out of the question sends nothing.</summary>
    [Fact]
    public async Task KeepingTheMakeUp_SendsNothing()
    {
        var makeUp = AMakeUp("Requested", null);
        makeUp.CanCancel = true;
        _enrollment.MakeUps = [makeUp];

        var (page, dialogs) = await OpenAsync(".th-make-up-cancel");
        page.Find(".th-make-up-any-class").TextContent.Should().Contain("You left the choice of the class to the trainer.");
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();

        _makeUps.Verify(client => client.CancelMakeUpAsync(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>The list leads to the missed classes once a class has begun, and an enrollment with none says so.</summary>
    [Fact]
    public void TheList_LeadsToTheMissedClasses_OnceAClassHasBegun()
    {
        var upcoming = AnEnrollment(AClass(DateTimeOffset.UtcNow.AddDays(4)));
        _enrollments.Setup(client => client.GetMineAsync(1, null)).ReturnsAsync(new PagedHttpResponseOfEnrollmentHttpResponse
        {
            Items = [_enrollment, upcoming],
            Page = 1,
            TotalCount = 2,
            TotalPages = 1
        });
        _enrollments.Setup(client => client.GetEnrollmentByIdAsync(upcoming.Id)).ReturnsAsync(upcoming);

        Render<Enrollments>().FindAll(".th-enrollment-missed").Should().ContainSingle()
            .Which.GetAttribute("href").Should().Be($"/account/enrollments/{_enrollment.Id}");

        var page = Detail();
        page.FindAll(".th-enrollment-missed").Should().BeEmpty();
        page.Find(".th-missed-none").TextContent.Should().Contain("No missed class can be made up right now.");
        Render<Enrollments>(parameters => parameters.Add(view => view.EnrollmentId, upcoming.Id))
            .FindAll(".th-missed-classes").Should().BeEmpty();
    }

    private IRenderedComponent<Enrollments> Detail() =>
        Render<Enrollments>(parameters => parameters.Add(view => view.EnrollmentId, _enrollment.Id));

    private async Task<(IRenderedComponent<Enrollments> Page, IRenderedComponent<MudDialogProvider> Dialogs)> OpenAsync(string button)
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Detail();
        await page.InvokeAsync(() => page.Find(button).Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().ContainSingle());
        return (page, dialogs);
    }

    private static Task GoToPageAsync(IRenderedComponent<MudDialogProvider> dialogs, int page) =>
        dialogs.InvokeAsync(() => dialogs.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(page));

    private void MayBeMadeUp() => _enrollment.MakeUpOpportunities =
    [
        new MakeUpOpportunityHttpResponse
        {
            TrainingOccurrenceId = _missed.Id, StartsAt = _missed.StartsAt, ClosesAt = _missed.StartsAt.AddDays(90)
        }
    ];

    private void Listing(int page, int of, params MakeUpClassHttpResponse[] classes) => _makeUps
        .Setup(client => client.GetMakeUpClassesAsync(_enrollment.Id, _missed.Id, page, null)).ReturnsAsync(APage(page, of, classes));

    private static PagedHttpResponseOfMakeUpClassHttpResponse APage(int page, int of, params MakeUpClassHttpResponse[] classes) =>
        new() { Items = [.. classes], Page = page, TotalPages = of, TotalCount = classes.Length };

    private MakeUpHttpResponse AMakeUp(string status, MakeUpClassHttpResponse? host) => new()
    {
        Id = Guid.CreateVersion7(),
        MissedOccurrenceId = _missed.Id,
        Status = status,
        RequestedAt = DateTimeOffset.UtcNow.AddDays(-2),
        ClosesAt = _missed.StartsAt.AddDays(90),
        ConfirmBy = status == "Proposed" ? DateTimeOffset.UtcNow.AddHours(20) : null,
        ProposalsLeft = 3,
        Class = host
    };

    private static MakeUpClassHttpResponse AHost(double inDays, string mode = "Onsite", string? city = "Brussels") => new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        TrainingOccurrenceId = Guid.CreateVersion7(),
        StartsAt = DateTimeOffset.UtcNow.AddDays(inDays),
        EndsAt = DateTimeOffset.UtcNow.AddDays(inDays).AddHours(3),
        Mode = mode,
        City = city
    };

    private static EnrollmentOccurrenceHttpResponse AClass(DateTimeOffset startsAt) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = startsAt,
        EndsAt = startsAt.AddHours(3),
        Seat = "Onsite",
        SeatChangesUntil = startsAt.AddHours(-48)
    };

    private static EnrollmentHttpResponse AnEnrollment(params EnrollmentOccurrenceHttpResponse[] classes) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingSessionId = Guid.CreateVersion7(),
        Seat = "Onsite",
        AgreedTitle = "Event storming",
        AgreedPrice = new TrainingSessionPriceHttpResponse { AmountExcludingVat = 100, AmountIncludingVat = 121 },
        EnrolledAt = DateTimeOffset.UtcNow.AddDays(-30),
        Status = "Confirmed",
        IsActive = true,
        Session = new EnrollmentSessionHttpResponse
        {
            TrainingId = Guid.CreateVersion7(),
            TrainingTitle = "Event storming",
            Status = "Published",
            Mode = "Onsite",
            Occurrences = [.. classes]
        }
    };

    private static async Task In(string culture, Func<Task> fact)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            await fact();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
