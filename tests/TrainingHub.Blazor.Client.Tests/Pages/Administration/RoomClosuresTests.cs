using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Administration;

/// <summary>The rooms the administration closes, the classes still booked in them, and their reopening (ADR 0205).</summary>
public sealed class RoomClosuresTests : ComponentTest
{
    private static readonly DateTimeOffset Start = new(2027, 6, 28, 7, 0, 0, TimeSpan.Zero);
    private readonly Mock<IRoomClosureClient> _client = new();

    /// <summary>Registers the client of the page and of its dialog.</summary>
    public RoomClosuresTests() => Services.AddSingleton(_client.Object);

    /// <summary>SES-32. A closure names its rooms, days and author, and each class nobody moved yet.</summary>
    [Theory]
    [InlineData("en", "Closed from", "Recorded by Ada Lovelace", "These classes stay where they are", "no longer in the catalog")]
    [InlineData("fr", "Fermées du", "Enregistrée par Ada Lovelace", "Ces séances restent où elles sont", "retirée du")]
    [InlineData("ru", "Закрыто:", "Запись внесена: Ada Lovelace", "Эти занятия остаются на своих местах", "удалён из каталога")]
    public void AClosure_ShowsItsAuthorAndTheClassesConcerned(string culture, string period, string author, string note, string untitled)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Reading(1, 1, Closure(AClass("Event storming"), AClass(null)));

            var card = Render<RoomClosures>().Find(".th-closure");

            card.QuerySelector(".th-closure-rooms")!.TextContent.Should().Be("BRU-1, BRU-2");
            card.QuerySelector(".th-closure-period")!.TextContent.Should().Contain(period)
                .And.Contain(SessionTimes.Day(new DateTime(2027, 6, 28))).And.Contain(SessionTimes.Day(new DateTime(2027, 6, 30)));
            card.QuerySelector(".th-closure-author")!.TextContent.Should().Contain(author);
            card.QuerySelector(".th-closure-reason")!.TextContent.Should().Be("New ventilation.");
            card.QuerySelector(".th-closure-affected")!.TextContent.Should().Contain(note);
            var classes = card.QuerySelectorAll(".th-closure-class");
            classes[0].TextContent.Should().Contain("Event storming").And.Contain(SessionTimes.Day(Start))
                .And.Contain(SessionTimes.Time(Start)).And.Contain("BRU-1");
            classes[1].TextContent.Should().Contain(untitled);
            card.QuerySelectorAll(".th-closure-lift").Should().ContainSingle();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A closure without bookings, one that is over and one reopened each say so, and only the first can be reopened.</summary>
    [Fact]
    public void EveryState_IsSaid()
    {
        var over = Closure();
        (over.InForce, over.DeclaredBy, over.LastDay) = (false, null, over.FirstDay);
        var lifted = Closure();
        (lifted.InForce, lifted.LiftedAt, lifted.LiftedBy) = (false, Start, "Grace Hopper");
        var anonymous = Closure();
        (anonymous.InForce, anonymous.LiftedAt) = (false, Start);
        Reading(1, 1, Closure(), over, lifted, anonymous);

        var cards = Render<RoomClosures>().FindAll(".th-closure");

        cards[0].QuerySelectorAll(".th-closure-free, .th-closure-lift").Should().HaveCount(2);
        cards[1].QuerySelector(".th-closure-over")!.TextContent.Should().Be("This closure is over.");
        cards[1].QuerySelector(".th-closure-period")!.TextContent.Should().Be($"Closed on {SessionTimes.Day(new DateTime(2027, 6, 28))}");
        cards[1].QuerySelector(".th-closure-author")!.TextContent.Should().Contain("a former administrator");
        cards[2].QuerySelector(".th-closure-lifted")!.TextContent.Should().Contain("Reopened by Grace Hopper");
        cards[3].QuerySelector(".th-closure-lifted")!.TextContent.Should().Contain("a former administrator");
        cards.Skip(1).SelectMany(card => card.QuerySelectorAll(".th-closure-lift")).Should().BeEmpty();
    }

    /// <summary>No closure is an empty page, and a failed read can be tried again.</summary>
    [Fact]
    public void AFailedRead_CanBeTriedAgain()
    {
        _client.SetupSequence(client => client.GetRoomClosuresAsync(1, 10))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(Page(0));
        var page = Render<RoomClosures>();

        page.FindAll(".th-closures-failed").Should().ContainSingle();
        page.Find(".th-closures-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-closures-none").Should().ContainSingle());
    }

    /// <summary>An answer for the page left behind never replaces the one asked for last.</summary>
    [Fact]
    public async Task AnEarlierPageThatArrivesLast_IsIgnored()
    {
        Reading(1, 3, Closure());
        var slow = new TaskCompletionSource<PagedHttpResponseOfRoomClosureHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.Setup(client => client.GetRoomClosuresAsync(2, 10)).Returns(slow.Task);
        var third = Closure();
        third.Rooms = ["THIRD"];
        Reading(3, 3, third);
        var page = Render<RoomClosures>();
        var pages = page.FindComponent<MudPagination>().Instance;

        var second = page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(2));
        await page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(3));
        slow.SetResult(Page(3, Closure()));
        await second;

        page.Find(".th-closure-rooms").TextContent.Should().Be("THIRD");
    }

    /// <summary>
    /// SES-32. What was just recorded is shown first with the classes it affects, even when its page is another one,
    /// and is not listed twice.
    /// </summary>
    [Fact]
    public async Task ClosingRooms_SendsEveryCode_AndShowsWhatIsStillBooked()
    {
        var recorded = Closure(AClass("Event storming"));
        Reading(1, 1, recorded);
        DeclareRoomClosureHttpRequest? sent = null;
        _client.Setup(client => client.DeclareRoomClosureAsync(It.IsAny<DeclareRoomClosureHttpRequest>()))
            .Callback((DeclareRoomClosureHttpRequest request) => sent = request).ReturnsAsync(recorded.Id);
        _client.Setup(client => client.GetRoomClosureByIdAsync(recorded.Id)).ReturnsAsync(recorded);
        var (page, dialogs) = await FilledAsync("BRU-1, BRU-2\nBRU-3");

        await dialogs.Find(".th-close-send").ClickAsync(new());

        page.WaitForAssertion(() => page.FindAll(".th-closures-recorded .th-closure-class").Should().ContainSingle());
        page.FindAll(".th-closure").Should().ContainSingle("the recorded closure is not listed twice");
        sent!.Rooms.Should().Equal("BRU-1", "BRU-2", "BRU-3");
        sent.FirstDay.Should().Be(new DateTimeOffset(2027, 6, 28, 0, 0, 0, TimeSpan.Zero));
        sent.LastDay.Should().Be(new DateTimeOffset(2027, 6, 30, 0, 0, 0, TimeSpan.Zero));
        sent.Reason.Should().Be("New ventilation.");
        Messages().Should().Contain("The rooms are closed.");
    }

    /// <summary>A closure recorded whose classes cannot be read is said to be recorded, and where to look.</summary>
    [Fact]
    public async Task AClosureRecordedButNotRead_SaysBoth()
    {
        Reading(1, 0);
        var id = Guid.CreateVersion7();
        _client.Setup(client => client.DeclareRoomClosureAsync(It.IsAny<DeclareRoomClosureHttpRequest>())).ReturnsAsync(id);
        _client.Setup(client => client.GetRoomClosureByIdAsync(id)).ThrowsAsync(ApiExceptions.Unreachable());
        var (page, dialogs) = await FilledAsync("BRU-1");

        await dialogs.Find(".th-close-send").ClickAsync(new());

        page.WaitForAssertion(() => Messages().Should().HaveCount(2));
        Messages().Should().Contain(message => message.Contains("could not be loaded"));
        page.FindAll(".th-closures-recorded").Should().BeEmpty();
    }

    /// <summary>A refusal stays in the dialog, where the choice can be corrected, and so does an unknown outcome.</summary>
    [Fact]
    public async Task ARefusedClosure_KeepsWhatWasEntered()
    {
        Reading(1, 0);
        _client.SetupSequence(client => client.DeclareRoomClosureAsync(It.IsAny<DeclareRoomClosureHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Refused(400, "The last closed day must be the first one or a later day."))
            .ThrowsAsync(ApiExceptions.Unreachable());
        var (_, dialogs) = await FilledAsync("BRU-1");

        await dialogs.Find(".th-close-send").ClickAsync(new());
        dialogs.Find(".th-close-error").TextContent.Should().Contain("The last closed day must be");
        dialogs.Find(".th-close-rooms textarea").GetAttribute("value").Should().Be("BRU-1");

        await dialogs.Find(".th-close-send").ClickAsync(new());
        dialogs.Find(".th-close-error").TextContent.Should().Contain("Check the list");
    }

    /// <summary>Nothing is sent while a part is missing, nor when the administrator backs out.</summary>
    [Fact]
    public async Task AnIncompleteClosure_CannotBeSent()
    {
        Reading(1, 0);
        var (page, dialogs) = await FilledAsync(" , ");

        dialogs.Find(".th-close-send").HasAttribute("disabled").Should().BeTrue();
        await dialogs.Find(".th-close-cancel").ClickAsync(new());

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-close-send").Should().BeEmpty());
        page.FindAll(".th-closures-recorded").Should().BeEmpty();
        _client.Verify(client => client.DeclareRoomClosureAsync(It.IsAny<DeclareRoomClosureHttpRequest>()), Times.Never);
    }

    /// <summary>SES-33. Reopening is confirmed first, then the list is read again whatever the answer.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Reopening_AsksFirst_AndReadsTheListAgain(bool confirmed, bool refused)
    {
        var closure = Closure();
        Reading(1, 1, closure);
        if (refused)
        {
            _client.Setup(client => client.LiftRoomClosureAsync(closure.Id))
                .ThrowsAsync(ApiExceptions.Refused(409, "These rooms were already reopened."));
        }

        var dialogs = Render<MudDialogProvider>();
        var page = Render<RoomClosures>();

        var lifting = page.Find(".th-closure-lift").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("BRU-1, BRU-2"));
        await dialogs.FindAll("button").Single(button => button.TextContent.Trim() == (confirmed ? "Reopen the rooms" : "Cancel")).ClickAsync(new());
        await lifting;

        _client.Verify(client => client.LiftRoomClosureAsync(closure.Id), confirmed ? Times.Once : Times.Never);
        _client.Verify(client => client.GetRoomClosuresAsync(1, 10), Times.Exactly(confirmed ? 2 : 1));
        Messages().Should().Equal(!confirmed ? [] : refused ? ["These rooms were already reopened."] : ["The rooms can be booked again."]);
    }

    // The dialog of the page, open, with these codes, three days and a reason.
    private async Task<(IRenderedComponent<RoomClosures> Page, IRenderedComponent<MudDialogProvider> Dialogs)> FilledAsync(string rooms)
    {
        Render<MudPopoverProvider>();
        var dialogs = Render<MudDialogProvider>();
        var page = Render<RoomClosures>();
        _ = page.Find(".th-closures-close").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-close-send").Should().ContainSingle());

        await dialogs.Find(".th-close-rooms textarea").InputAsync(new() { Value = rooms });
        await dialogs.Find(".th-close-reason textarea").InputAsync(new() { Value = "New ventilation." });
        var days = dialogs.FindComponents<MudDatePicker>();
        await dialogs.InvokeAsync(() => days[0].Instance.DateChanged.InvokeAsync(new DateTime(2027, 6, 28)));
        await dialogs.InvokeAsync(() => days[1].Instance.DateChanged.InvokeAsync(new DateTime(2027, 6, 30)));

        return (page, dialogs);
    }

    private IEnumerable<string> Messages() => Shown().Select(snack => snack.Message ?? string.Empty);

    private void Reading(int page, int totalPages, params RoomClosureHttpResponse[] closures)
        => _client.Setup(client => client.GetRoomClosuresAsync(page, 10)).ReturnsAsync(Page(totalPages, closures));

    private static PagedHttpResponseOfRoomClosureHttpResponse Page(int totalPages, params RoomClosureHttpResponse[] closures)
        => new() { Items = [.. closures], TotalPages = totalPages };

    private static RoomClosureHttpResponse Closure(params AffectedClassHttpResponse[] classes) => new()
    {
        Id = Guid.CreateVersion7(),
        Rooms = ["BRU-1", "BRU-2"],
        FirstDay = new DateTimeOffset(2027, 6, 28, 0, 0, 0, TimeSpan.Zero),
        LastDay = new DateTimeOffset(2027, 6, 30, 0, 0, 0, TimeSpan.Zero),
        Reason = "New ventilation.",
        DeclaredBy = "Ada Lovelace",
        DeclaredAt = Start.AddDays(-30),
        InForce = true,
        AffectedClasses = [.. classes]
    };

    private static AffectedClassHttpResponse AClass(string? title) => new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        TrainingOccurrenceId = Guid.CreateVersion7(),
        TrainingTitle = title,
        RoomCode = "BRU-1",
        StartsAt = Start,
        EndsAt = Start.AddHours(3)
    };
}
