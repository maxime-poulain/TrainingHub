using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>The make-up requests a trainer reads, and the class they propose or the refusal they send (ADR 0200).</summary>
public sealed class MakeUpRequestsTests : ComponentTest
{
    private readonly Mock<IMakeUpRequestClient> _requests = new();
    private readonly Mock<ITrainingSessionClient> _sessions = new();
    private readonly Guid _trainingId = Guid.CreateVersion7();

    /// <summary>Registers the clients of the page and of its dialog.</summary>
    public MakeUpRequestsTests()
    {
        Services.AddSingleton(_requests.Object);
        Services.AddSingleton(_sessions.Object);
    }

    /// <summary>
    /// ENR-76, ENR-103. Each request says who, which class, until when and how many proposals are left, and only one that
    /// waits is answered.
    /// </summary>
    [Theory]
    [InlineData("en", "A proposal holds one place for the participant for three days at most", "Missed class 2:", "Proposed, with a place held. The participant can confirm until", "expected as a guest", "Proposals left for this missed class: 2 of 3.")]
    [InlineData("fr", "Une proposition réserve une place au participant pendant trois jours au plus", "Séance 2 manquée :", "Proposée, avec une place réservée. Le participant peut confirmer jusqu’au", "en tant qu’invité", "Propositions restantes pour cette séance manquée : 2 sur 3.")]
    [InlineData("ru", "Предложение закрепляет место за участником не более чем на три дня", "Пропущенное занятие № 2:", "Предложено, место закреплено. Участник может подтвердить до", "как гость", "Осталось предложений для этого пропущенного занятия: 2 из 3.")]
    public void EveryRequest_IsReadWithWhatItWaitsFor(string culture, string intro, string missed, string proposed, string booked, string left)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var nameless = ARequest("Booked", AHost(3));
            (nameless.Firstname, nameless.Lastname, nameless.TrainingTitle, nameless.MissedNumber, nameless.Seat) = (null, null, null, null, "Remote");
            Listing(ARequest("Requested", AHost(5)), ARequest("Proposed", AHost(4)), nameless);

            var page = Render<MakeUpRequests>();

            page.Find(".th-make-up-intro").TextContent.Should().Contain(intro);
            var cards = page.FindAll(".th-make-up-request");
            cards.Should().HaveCount(3);
            cards[0].QuerySelector(".th-make-up-participant")!.TextContent.Should().Be("Ada Lovelace");
            cards[0].QuerySelector(".th-make-up-missed")!.TextContent.Should().Contain(missed);
            cards[1].QuerySelector(".th-make-up-standing")!.TextContent.Should().Contain(proposed);
            cards[2].QuerySelector(".th-make-up-standing")!.TextContent.Should().Contain(booked);
            cards[2].QuerySelector(".th-make-up-participant")!.TextContent.Should().NotBeNullOrWhiteSpace();
            cards.Select(card => card.QuerySelectorAll(".th-make-up-propose, .th-make-up-refuse").Length).Should().Equal(2, 0, 0);
            cards.Select(card => card.QuerySelector(".th-make-up-proposals")?.TextContent.Trim()).Should().Equal(left, left, null);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A request without a class leaves the choice to the trainer, and a reopened one names the class lost.</summary>
    [Fact]
    public void ARequest_SaysWhetherAClassIsLostOrLeftToTheTrainer()
    {
        var reopened = ARequest("Requested", AHost(5));
        reopened.Reopened = true;
        Listing(ARequest("Requested", null), reopened);

        var cards = Render<MakeUpRequests>().FindAll(".th-make-up-request");

        cards[0].QuerySelector(".th-make-up-standing")!.TextContent.Should().Contain("leaves the choice of the class to you");
        cards[1].QuerySelector(".th-make-up-standing")!.TextContent.Should().Contain("can no longer be used");
        cards[1].QuerySelectorAll(".th-make-up-lost").Should().ContainSingle();
    }

    /// <summary>ENR-77. The trainer reads that a proposal was not confirmed in time, and may answer again.</summary>
    [Theory]
    [InlineData("en", "The proposal was not confirmed in time and its place was released. Propose a class again, or refuse.")]
    [InlineData("fr", "La proposition n’a pas été confirmée à temps et la place a été libérée. Proposez de nouveau une séance, ou refusez.")]
    [InlineData("ru", "Предложение не подтвердили вовремя, и место освобождено. Предложите занятие ещё раз или откажите.")]
    public void ALapsedProposal_SaysSo_AndMayBeAnsweredAgain(string culture, string standing)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var lapsed = ARequest("Requested", AHost(5));
            lapsed.ConfirmBy = DateTimeOffset.UtcNow.AddMinutes(-1);
            Listing(lapsed, ARequest("Requested", AHost(5)));

            var cards = Render<MakeUpRequests>().FindAll(".th-make-up-request");

            cards[0].QuerySelector(".th-make-up-standing")!.TextContent.Should().Be(standing);
            cards[0].QuerySelectorAll(".th-make-up-considered, .th-make-up-lost").Should().BeEmpty();
            cards[0].QuerySelectorAll(".th-make-up-propose, .th-make-up-refuse").Should().HaveCount(2);
            cards[1].QuerySelectorAll(".th-make-up-standing").Should().BeEmpty();
            cards[1].QuerySelectorAll(".th-make-up-considered").Should().ContainSingle();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>ENR-76. A suspended trainer reads the requests and answers none.</summary>
    [Fact]
    public void ASuspendedTrainer_ReadsWithoutAnswering()
    {
        Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(true, "Review"));
        Listing(ARequest("Requested", null));

        var page = Render<MakeUpRequests>();

        page.FindAll(".th-make-up-readonly").Should().ContainSingle();
        page.FindAll(".th-make-up-request").Should().ContainSingle();
        page.FindAll(".th-make-up-propose, .th-make-up-refuse").Should().BeEmpty();
    }

    /// <summary>
    /// ENR-104. The proposal lists the trainer's published classes in time, from every page, soonest first, and none of a
    /// session whose enrollment has not opened.
    /// </summary>
    [Fact]
    public async Task AProposal_ChoosesAmongTheTrainersOwnClassesInTime()
    {
        var wished = AClass(5);
        var soonest = AClass(2);
        var postponed = AClass(3);
        postponed.Postponed = true;
        var request = ARequest("Requested", AHost(5, wished.Id));
        Listing(request);
        Giving(1, 2, ASession("Published", wished, AClass(200)), ASession("Draft", AClass(6)));
        var unopened = ASession("Published", AClass(4));
        unopened.EnrollmentOpensAt = DateTimeOffset.UtcNow.AddDays(1);
        Giving(2, 2, ASession("Published", AClass(-1), soonest, postponed), unopened);

        var (page, dialogs) = await OpenAsync(".th-make-up-propose");
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-propose-class").Should().HaveCount(2));
        dialogs.Find(".th-propose-holds").TextContent.Should().Contain("holds one place on that date for three days").And.Contain("uses one of three");
        var choices = dialogs.FindAll(".th-propose-class");
        choices[0].TextContent.Should().Contain(SessionTimes.Day(soonest.StartsAt)).And.Contain("Seats taken in the room: 4 of 12");
        choices[1].QuerySelectorAll(".th-propose-considered").Should().ContainSingle();
        dialogs.Find(".th-propose-send").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().StartWith("Proposal sent."));
        _requests.Verify(client => client.ProposeMakeUpAsync(request.Id,
            It.Is<MakeUpClassHttpRequest>(proposed => proposed.TrainingOccurrenceId == wished.Id)), Times.Once);
        _requests.Verify(client => client.GetMakeUpRequestsAsync(1, null), Times.Exactly(2));
    }

    /// <summary>A class that was lost is not chosen again for the trainer, and nothing is sent before a choice.</summary>
    [Fact]
    public async Task AReopenedRequest_ChoosesNothingForTheTrainer()
    {
        var lost = AClass(5);
        var request = ARequest("Requested", AHost(5, lost.Id));
        request.Reopened = true;
        Listing(request);
        Giving(1, 1, ASession("Published", lost));

        var (_, dialogs) = await OpenAsync(".th-make-up-propose");
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-propose-class").Should().ContainSingle());

        dialogs.Find(".th-propose-send").HasAttribute("disabled").Should().BeTrue();
        dialogs.FindAll(".th-propose-considered").Should().BeEmpty();
        dialogs.Find(".th-propose-class input").Click();
        dialogs.Find(".th-propose-send").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>A class refused leaves the others. A request answered meanwhile leaves nothing to propose.</summary>
    [Theory]
    [InlineData(400, "Every seat in the room is taken for that occurrence.", false)]
    [InlineData(409, "This request changed or was already answered. Review it again.", true)]
    [InlineData(0, "Your answer may not have reached us.", true)]
    public async Task ARefusedProposal_IsReadInTheDialog(int status, string message, bool stale)
    {
        var day = AClass(5);
        Listing(ARequest("Requested", AHost(5, day.Id)));
        Giving(1, 1, ASession("Published", day));
        _requests.Setup(client => client.ProposeMakeUpAsync(It.IsAny<Guid>(), It.IsAny<MakeUpClassHttpRequest>()))
            .ThrowsAsync(status == 0 ? new HttpRequestException("lost") : ApiExceptions.RefusedWithDomainErrors(status, message));

        var (_, dialogs) = await OpenAsync(".th-make-up-propose");
        dialogs.WaitForElement(".th-propose-send").Click();

        dialogs.WaitForAssertion(() => dialogs.Find(".th-make-up-error").TextContent.Should().Contain(message));
        dialogs.FindAll(".th-propose-send").Should().HaveCount(stale ? 0 : 1);
        _requests.Verify(client => client.GetMakeUpRequestsAsync(1, null), Times.Exactly(stale ? 2 : 1));
        dialogs.Find(".th-make-up-dismiss").Click();
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().BeEmpty());
    }

    /// <summary>
    /// ENR-76. What a proposal costs and holds is read before the classes, and a refusal beside the buttons, so that
    /// neither is lost under a long list.
    /// </summary>
    [Fact]
    public async Task ALongList_HidesNeitherTheConsequenceNorTheRefusal()
    {
        var days = Enumerable.Range(2, 9).Select(inDays => AClass(inDays)).ToArray();
        Listing(ARequest("Requested", AHost(2, days[0].Id)));
        Giving(1, 1, ASession("Published", days));
        _requests.Setup(client => client.ProposeMakeUpAsync(It.IsAny<Guid>(), It.IsAny<MakeUpClassHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "Every seat in the room is taken for that occurrence."));

        var (_, dialogs) = await OpenAsync(".th-make-up-propose");
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-propose-class").Should().HaveCount(9));
        dialogs.Find(".th-propose-send").Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-make-up-error").Should().ContainSingle());
        dialogs.FindAll(".th-propose-holds, .th-propose-classes, .th-make-up-error").Select(part => part.ClassList.First(name => name.StartsWith("th-", StringComparison.Ordinal)))
            .Should().Equal("th-propose-holds", "th-propose-classes", "th-make-up-error");
        dialogs.Find(".mud-dialog-actions [role=alert] .th-make-up-error").TextContent.Should().Contain("Every seat in the room is taken for that occurrence.");
    }

    /// <summary>
    /// ENR-76. After each answer the page behind the dialog reads the requests again and shows them once that read answers,
    /// without anything else to click.
    /// </summary>
    [Theory]
    [InlineData("propose", "Proposed", "Proposal sent.")]
    [InlineData("propose too late", "Booked", null)]
    [InlineData("refuse", "Booked", "Request refused.")]
    public async Task ThePageBehind_ShowsTheRequestsAgain_OnceTheyAreRead(string action, string status, string? told)
    {
        var day = AClass(5);
        var request = ARequest("Requested", AHost(5, day.Id));
        Giving(1, 1, ASession("Published", day));
        _requests.Setup(client => client.ProposeMakeUpAsync(request.Id, It.IsAny<MakeUpClassHttpRequest>())).Returns(() => told is null
            ? Task.FromException(ApiExceptions.RefusedWithDomainErrors(409, "Already answered."))
            : Task.CompletedTask);
        var reread = new TaskCompletionSource<PagedHttpResponseOfMakeUpRequestHttpResponse>();
        _requests.SetupSequence(client => client.GetMakeUpRequestsAsync(1, null)).ReturnsAsync(APage(1, 1, request)).Returns(reread.Task);

        var (page, dialogs) = await OpenAsync(action == "refuse" ? ".th-make-up-refuse" : ".th-make-up-propose");
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Single(button =>
            button.TextContent.Trim() == (action == "refuse" ? "Refuse" : "Send the proposal")).Click());
        page.WaitForAssertion(() => _requests.Verify(client => client.GetMakeUpRequestsAsync(1, null), Times.Exactly(2)));
        await page.InvokeAsync(() => reread.SetResult(APage(1, 1, ARequest(status, AHost(4)))));

        page.WaitForAssertion(() => page.FindAll(".th-make-up-status").Should().ContainSingle().Which.TextContent.Trim().Should().Be(status));
        page.FindAll(".th-make-up-propose, .th-make-up-requests-loading").Should().BeEmpty();
        Shown().Should().HaveCount(told is null ? 0 : 1).And.OnlyContain(shown => shown.Message!.StartsWith(told!, StringComparison.Ordinal));
    }

    /// <summary>No class in time says so, and sessions that cannot be read are asked for again.</summary>
    [Fact]
    public async Task WithoutAClass_NothingIsProposed()
    {
        Listing(ARequest("Requested", null));
        _sessions.SetupSequence(client => client.GetTrainingSessionsByTrainingAsync(_trainingId, 1, 100))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(new PagedHttpResponseOfTrainingSessionHttpResponse { Page = 1, TotalPages = 1 });

        var (_, dialogs) = await OpenAsync(".th-make-up-propose");
        dialogs.WaitForElement(".th-propose-retry").Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-propose-none").Should().ContainSingle());
        dialogs.Find(".th-propose-send").HasAttribute("disabled").Should().BeTrue();
    }

    /// <summary>A refusal says what the participant reads, asks first and reports what became of it.</summary>
    [Theory]
    [InlineData(0, "Request refused. The participant is told by email.")]
    [InlineData(409, "This request changed or was already answered. Review it again.")]
    [InlineData(503, "Your answer may not have reached us. Review the request below before trying again.")]
    public async Task Refusing_AsksFirst_ThenSaysWhatBecameOfIt(int status, string told)
    {
        var request = ARequest("Requested", null);
        Listing(request);
        if (status != 0)
        {
            _requests.Setup(client => client.RefuseMakeUpAsync(request.Id)).ThrowsAsync(
                status == 503 ? ApiExceptions.Unreachable() : ApiExceptions.RefusedWithDomainErrors(status, told));
        }

        var (page, dialogs) = await OpenAsync(".th-make-up-refuse");
        dialogs.Markup.Should().Contain("Ada Lovelace will read that no equivalent class was found");
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Refuse").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(told));
        page.WaitForAssertion(() => _requests.Verify(client => client.GetMakeUpRequestsAsync(1, null), Times.Exactly(2)));
    }

    /// <summary>Backing out of a refusal sends nothing.</summary>
    [Fact]
    public async Task KeepingARequest_SendsNothing()
    {
        Listing(ARequest("Requested", null));

        var (_, dialogs) = await OpenAsync(".th-make-up-refuse");
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();

        _requests.Verify(client => client.RefuseMakeUpAsync(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>An empty list, a failed read and its retry each say so.</summary>
    [Fact]
    public void AnEmptyListAndAFailedRead_AreToldApart()
    {
        _requests.SetupSequence(client => client.GetMakeUpRequestsAsync(1, null))
            .ThrowsAsync(ApiExceptions.Unreachable()).ReturnsAsync(APage(1, 1));

        var page = Render<MakeUpRequests>();
        page.FindAll(".th-make-up-requests-failed").Should().ContainSingle();
        page.Find(".th-make-up-requests-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-make-up-requests-none").Should().ContainSingle());
    }

    /// <summary>A second page is read, and once its last request is answered the first one is shown.</summary>
    [Fact]
    public async Task APageThatEmptied_FallsBackToTheLastOne()
    {
        _requests.Setup(client => client.GetMakeUpRequestsAsync(1, null)).ReturnsAsync(() => APage(1, 2, ARequest("Requested", null)));
        _requests.SetupSequence(client => client.GetMakeUpRequestsAsync(2, null))
            .ReturnsAsync(APage(2, 2, ARequest("Booked", AHost(3)))).ReturnsAsync(APage(2, 1));

        var page = Render<MakeUpRequests>();
        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));
        page.WaitForAssertion(() => page.Find(".th-make-up-status").TextContent.Trim().Should().Be("Booked"));
        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        page.WaitForAssertion(() => page.Find(".th-make-up-status").TextContent.Trim().Should().Be("Requested"));
    }

    /// <summary>A page answered last is ignored once another one was asked for.</summary>
    [Fact]
    public async Task AnEarlierPageArrivingLast_IsIgnored()
    {
        var second = new TaskCompletionSource<PagedHttpResponseOfMakeUpRequestHttpResponse>();
        _requests.Setup(client => client.GetMakeUpRequestsAsync(1, null)).ReturnsAsync(APage(1, 2, ARequest("Requested", null)));
        _requests.Setup(client => client.GetMakeUpRequestsAsync(2, null)).Returns(second.Task);

        var page = Render<MakeUpRequests>();
        var pages = page.FindComponent<MudPagination>().Instance;
        var stale = page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(2));
        await page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(1));
        second.SetResult(APage(2, 2, ARequest("Booked", AHost(3))));
        await stale;

        page.Find(".th-make-up-status").TextContent.Trim().Should().Be("Requested");
    }

    private async Task<(IRenderedComponent<MakeUpRequests> Page, IRenderedComponent<MudDialogProvider> Dialogs)> OpenAsync(string button)
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Render<MakeUpRequests>();
        await page.InvokeAsync(() => page.Find(button).Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().ContainSingle());
        return (page, dialogs);
    }

    private void Listing(params MakeUpRequestHttpResponse[] requests) =>
        _requests.Setup(client => client.GetMakeUpRequestsAsync(1, null)).ReturnsAsync(APage(1, 1, requests));

    private static PagedHttpResponseOfMakeUpRequestHttpResponse APage(int page, int of, params MakeUpRequestHttpResponse[] requests) =>
        new() { Items = [.. requests], Page = page, TotalPages = of, TotalCount = requests.Length };

    private void Giving(int page, int of, params TrainingSessionHttpResponse[] sessions) => _sessions
        .Setup(client => client.GetTrainingSessionsByTrainingAsync(_trainingId, page, 100))
        .ReturnsAsync(new PagedHttpResponseOfTrainingSessionHttpResponse { Items = [.. sessions], Page = page, TotalPages = of });

    private MakeUpRequestHttpResponse ARequest(string status, MakeUpClassHttpResponse? host) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingId = _trainingId,
        TrainingTitle = "Event storming",
        Firstname = "Ada",
        Lastname = "Lovelace",
        Status = status,
        ProposalsLeft = 2,
        MissedStart = DateTimeOffset.UtcNow.AddDays(-10),
        MissedNumber = 2,
        RequestedAt = DateTimeOffset.UtcNow.AddDays(-1),
        ClosesAt = DateTimeOffset.UtcNow.AddDays(80),
        ConfirmBy = status == "Proposed" ? DateTimeOffset.UtcNow.AddHours(20) : null,
        Class = host
    };

    private static MakeUpClassHttpResponse AHost(double inDays, Guid? id = null) => new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        TrainingOccurrenceId = id ?? Guid.CreateVersion7(),
        StartsAt = DateTimeOffset.UtcNow.AddDays(inDays),
        EndsAt = DateTimeOffset.UtcNow.AddDays(inDays).AddHours(3),
        Mode = "Hybrid",
        City = "Brussels"
    };

    private static TrainingOccurrenceHttpResponse AClass(double inDays) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = DateTimeOffset.UtcNow.AddDays(inDays),
        EndsAt = DateTimeOffset.UtcNow.AddDays(inDays).AddHours(3),
        OnsiteSeatsTaken = 4
    };

    private TrainingSessionHttpResponse ASession(string status, params TrainingOccurrenceHttpResponse[] classes) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingId = _trainingId,
        Status = status,
        EnrollmentOpensAt = DateTimeOffset.UtcNow.AddDays(-1),
        Delivery = new TrainingSessionDeliveryHttpResponse { Mode = "Onsite", OnsiteCapacity = 12 },
        Occurrences = [.. classes]
    };
}
