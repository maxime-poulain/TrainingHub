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

/// <summary>The reported comments, the decisions about them and the searches for their author (ADR 0222).</summary>
public sealed class CommentReportsTests : ComponentTest
{
    private const string Insult = "What an idiot.";
    private const string Version = "\"AAAB\"";
    private static readonly DateTimeOffset ReportedAt = new(2027, 6, 28, 7, 0, 0, TimeSpan.Zero);
    private readonly Mock<ICommentReportAdministrationClient> _client = new();

    /// <summary>Registers the client of the page.</summary>
    public CommentReportsTests() => Services.AddSingleton(_client.Object);

    /// <summary>
    /// ENR-116, AC-ENR-101. A removed comment says what it was about, its words, why it was reported, who removed it and who
    /// looked for its author, in the reader's language.
    /// </summary>
    [Theory]
    [InlineData("en", "About the trainer of: Event storming", "also says: “Too short.”", "Reported as insulting", "Removed by Ada Lovelace", "Grace Hopper, on")]
    [InlineData("fr", "Sur le formateur de : Event storming", "dit aussi : « Too short. »", "Signalé comme injurieux", "Retiré par Ada Lovelace", "Grace Hopper, le")]
    [InlineData("ru", "О преподавателе тренинга: Event storming", "также написано: «Too short.»", "Жалоба на оскорбление", "Комментарий удалён: Ada Lovelace", "Grace Hopper, ")]
    public void ARemovedComment_SaysEverythingButItsAuthor(
        string culture, string about, string other, string ground, string decision, string search)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var report = Decided("Removed");
            report.OtherComment = "Too short.";
            report.Searches = [new AuthorSearchHttpResponse { RequestedBy = "Grace Hopper", RequestedAt = ReportedAt, Reason = "Complaint 12." }];
            Reading("Pending", 1, 1, report);

            var card = Render<CommentReports>().Find(".th-report");

            card.QuerySelector(".th-report-subject")!.TextContent.Should().Be(about);
            card.QuerySelector(".th-report-comment")!.TextContent.Should().Be(Insult);
            Plain(card.QuerySelector(".th-report-other")!.TextContent).Should().Contain(other);
            card.QuerySelector(".th-report-ground")!.TextContent.Should().Contain(ground)
                .And.Contain(SessionTimes.Day(ReportedAt)).And.Contain(SessionTimes.Time(ReportedAt));
            card.QuerySelector(".th-report-decision")!.TextContent.Should().Contain(decision);
            card.QuerySelector(".th-report-search-made")!.TextContent.Should().Contain(search).And.EndWith("Complaint 12.");
            card.QuerySelectorAll(".th-report-search").Should().ContainSingle();
            card.QuerySelectorAll(".th-report-keep, .th-report-remove, .th-report-found").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A comment that waits asks for a decision and offers no search. One that was kept offers neither. What is no longer
    /// known is said.
    /// </summary>
    [Fact]
    public void WhatCanBeDone_FollowsWhereTheReportStands()
    {
        var waiting = Report();
        (waiting.Subject, waiting.Ground, waiting.TrainingTitle) = ("Training", "Discriminatory", null);
        var kept = Decided("Kept");
        kept.DecidedBy = null;
        Reading("Pending", 1, 1, waiting, kept);

        var cards = Render<CommentReports>().FindAll(".th-report");

        cards[0].QuerySelector(".th-report-subject")!.TextContent.Should().Be("About the training: a training no longer known");
        cards[0].QuerySelector(".th-report-ground")!.TextContent.Should().Contain("Reported as discriminatory");
        cards[0].QuerySelectorAll(".th-report-keep, .th-report-remove").Should().HaveCount(2);
        cards[0].QuerySelectorAll(".th-report-search, .th-report-decision, .th-report-other").Should().BeEmpty();
        cards[1].QuerySelector(".th-report-decision")!.TextContent.Should().Contain("Kept by an administrator");
        cards[1].QuerySelectorAll("button").Should().BeEmpty();
    }

    /// <summary>The list opens on the reports that wait, and shows the decided ones when asked.</summary>
    [Fact]
    public async Task TheStatus_ChoosesTheList()
    {
        Reading("Pending", 1, 1);
        Reading("Removed", 1, 1, Decided("Removed"));
        Render<MudPopoverProvider>();
        var page = Render<CommentReports>();
        page.FindAll(".th-reports-none").Should().ContainSingle();

        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("Removed"));

        page.FindAll(".th-report").Should().ContainSingle();
        page.FindAll(".th-reports-none").Should().BeEmpty();
    }

    /// <summary>A failed read can be tried again.</summary>
    [Fact]
    public void AFailedRead_CanBeTriedAgain()
    {
        _client.SetupSequence(client => client.GetCommentReportsAsync("Pending", 1, 10))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(Page(0));
        var page = Render<CommentReports>();

        page.FindAll(".th-reports-failed").Should().ContainSingle();
        page.Find(".th-reports-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-reports-none").Should().ContainSingle());
    }

    /// <summary>An answer for the page left behind never replaces the one asked for last.</summary>
    [Fact]
    public async Task AnEarlierPageThatArrivesLast_IsIgnored()
    {
        Reading("Pending", 1, 3, Report());
        var slow = new TaskCompletionSource<PagedHttpResponseOfCommentReportHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.Setup(client => client.GetCommentReportsAsync("Pending", 2, 10)).Returns(slow.Task);
        var third = Report();
        third.Comment = "Third page.";
        Reading("Pending", 3, 3, third);
        var page = Render<CommentReports>();
        var pages = page.FindComponent<MudPagination>().Instance;

        var second = page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(2));
        await page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(3));
        slow.SetResult(Page(3, Report()));
        await second;

        page.Find(".th-report-comment").TextContent.Should().Be("Third page.");
    }

    /// <summary>The last page is left once the decision on its only report emptied it.</summary>
    [Fact]
    public async Task AnEmptiedLastPage_ShowsTheFirst()
    {
        Reading("Pending", 1, 2, Report());
        Reading("Pending", 2, 1);
        var page = Render<CommentReports>();

        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        page.FindAll(".th-report").Should().ContainSingle();
    }

    /// <summary>
    /// AC-ENR-98, AC-ENR-99. The question quotes the comment as it now stands, says what a removal costs its author, and the
    /// decision carries the version just read. The list is read again whatever the answer.
    /// </summary>
    [Theory]
    [InlineData(".th-report-remove", "Removed", "The other comment of the same answer and all its stars go with it", "The answer has been removed.")]
    [InlineData(".th-report-keep", "Kept", "Nobody can report it again unless its author rewrites it", "The comment stays on the public pages.")]
    public async Task ADecision_IsConfirmedOnTheLatestWords(string button, string decision, string consequence, string done)
    {
        var report = Report();
        Reading("Pending", 1, 1, report);
        var rewritten = Report();
        rewritten.Comment = "Still an idiot.";
        Serving(report.Id, rewritten);
        var (page, dialogs) = Open();

        var deciding = page.Find(button).ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find(".mud-dialog-content").TextContent.Should().Contain("Still an idiot.").And.Contain(consequence));
        page.Find(button).HasAttribute("disabled").Should().BeTrue("one decision at a time");
        await dialogs.Find(".th-confirmation-yes").ClickAsync(new());
        await deciding;

        _client.Verify(client => client.DecideCommentReportAsync(
            report.Id, Version, It.Is<DecideCommentReportHttpRequest>(request => request.Decision == decision)), Times.Once);
        _client.Verify(client => client.GetCommentReportsAsync("Pending", 1, 10), Times.Exactly(2));
        Messages().Should().Equal(done);
    }

    /// <summary>AC-ENR-99. Backing out decides nothing, and a refusal says why.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADecisionNotTaken_IsSaid(bool refused)
    {
        var report = Report();
        Reading("Pending", 1, 1, report);
        Serving(report.Id, report);
        _client.Setup(client => client.DecideCommentReportAsync(report.Id, Version, It.IsAny<DecideCommentReportHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(412, "This comment changed at the same time."));
        var (page, dialogs) = Open();

        var deciding = page.Find(".th-report-remove").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-confirmation-yes").Should().ContainSingle());
        await dialogs.Find(refused ? ".th-confirmation-yes" : ".th-confirmation-cancel").ClickAsync(new());
        await deciding;

        Messages().Should().Equal(refused ? ["This comment changed at the same time."] : []);
        page.Find(".th-report-remove").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>AC-ENR-103. A report that is gone, decided by somebody else or unreadable asks no question.</summary>
    [Theory]
    [InlineData(404, "This comment no longer exists, so there is nothing left to decide or to look for.")]
    [InlineData(503, "The reports could not be loaded.")]
    [InlineData(200, "Another administrator already decided about this comment.")]
    public async Task AReportThatMovedOn_AsksNothing(int status, string message)
    {
        var report = Report();
        Reading("Pending", 1, 1, report);
        if (status == 200)
        {
            Serving(report.Id, Decided("Kept"));
        }
        else
        {
            _client.Setup(client => client.GetCommentReportByIdAsync(report.Id)).ThrowsAsync(ApiExceptions.Bare(status));
        }

        var (page, dialogs) = Open();

        await page.Find(".th-report-keep").ClickAsync(new());

        dialogs.FindAll(".mud-dialog").Should().BeEmpty();
        Messages().Should().Equal(message);
        _client.Verify(client => client.GetCommentReportsAsync("Pending", 1, 10), Times.Exactly(2));
    }

    /// <summary>
    /// AC-ENR-101. The administrator gives a reason, reads that it is recorded and who can read it, then reads the member ID
    /// on the report. A member ID that could not be read is asked for again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASearch_ShowsTheMemberToWhoeverAsked(bool readable)
    {
        var report = Decided("Removed");
        Reading("Pending", 1, 1, report);
        var (search, member) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        _client.Setup(client => client.SearchCommentAuthorAsync(
            report.Id, It.Is<SearchCommentAuthorHttpRequest>(request => request.Reason == "Complaint 12."))).ReturnsAsync(search);
        var finding = _client.Setup(client => client.GetFoundAuthorAsync(report.Id, search));
        if (readable)
        {
            finding.ReturnsAsync(new FoundAuthorHttpResponse { MemberId = member });
        }
        else
        {
            finding.ThrowsAsync(ApiExceptions.Unreachable());
        }

        var (page, dialogs) = Open();

        var searching = page.Find(".th-report-search").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.Find(".mud-dialog").TextContent.Should().ContainAll(
            "Event storming", "Your name, the date and your reason are recorded", "Every administrator can read this reason."));
        await AnswerAsync(dialogs, "Find the author");
        await searching;

        page.FindAll(".th-report-found").Select(found => found.TextContent.Trim()).Should().Equal(readable ? [$"Member ID of the author: {member}"] : []);
        Messages().Should().Equal(readable
            ? ["Your search is recorded."]
            : ["Your search is recorded.", "Your search is recorded, but the member ID could not be read. Search again to see it."]);
    }

    /// <summary>ENR-122. A search refused finds nobody, and one nobody confirmed is not sent.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASearchNotMade_FindsNobody(bool refused)
    {
        var report = Decided("Removed");
        Reading("Pending", 1, 1, report);
        _client.Setup(client => client.SearchCommentAuthorAsync(report.Id, It.IsAny<SearchCommentAuthorHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "TrainingHub no longer knows who wrote this comment."));
        var (page, dialogs) = Open();

        var searching = page.Find(".th-report-search").ClickAsync(new());
        dialogs.WaitForAssertion(() => dialogs.FindAll("textarea").Should().NotBeEmpty());
        await AnswerAsync(dialogs, refused ? "Find the author" : "Cancel");
        await searching;

        page.FindAll(".th-report-found").Should().BeEmpty();
        Messages().Should().Equal(refused ? ["TrainingHub no longer knows who wrote this comment."] : []);
        _client.Verify(client => client.GetFoundAuthorAsync(It.IsAny<Guid>(), It.IsAny<Guid>()), Times.Never);
    }

    private (IRenderedComponent<CommentReports> Page, IRenderedComponent<MudDialogProvider> Dialogs) Open()
    {
        var dialogs = Render<MudDialogProvider>();
        return (Render<CommentReports>(), dialogs);
    }

    // The form accepts the reason on a later render, so the button is waited for.
    private static async Task AnswerAsync(IRenderedComponent<MudDialogProvider> dialogs, string button)
    {
        await dialogs.Find("textarea").InputAsync(new() { Value = "Complaint 12." });
        dialogs.WaitForAssertion(() => Button().HasAttribute("disabled").Should().BeFalse());
        await Button().ClickAsync(new());

        AngleSharp.Dom.IElement Button() => dialogs.FindAll("button").Single(candidate => candidate.TextContent.Trim() == button);
    }

    private IEnumerable<string> Messages() => Shown().Select(snack => snack.Message ?? string.Empty);

    private void Reading(string status, int page, int totalPages, params CommentReportHttpResponse[] reports)
        => _client.Setup(client => client.GetCommentReportsAsync(status, page, 10)).ReturnsAsync(Page(totalPages, reports));

    private void Serving(Guid id, CommentReportHttpResponse report)
        => _client.Setup(client => client.GetCommentReportByIdAsync(id)).ReturnsAsync(new SwaggerResponse<CommentReportHttpResponse>(
            200, new Dictionary<string, IEnumerable<string>> { ["ETag"] = [Version] }, report));

    // French typography puts narrow spaces around its quotation marks.
    private static string Plain(string text) => text.Replace('\u202f', ' ').Replace('\u00a0', ' ');

    private static PagedHttpResponseOfCommentReportHttpResponse Page(int totalPages, params CommentReportHttpResponse[] reports)
        => new() { Items = [.. reports], TotalPages = totalPages };

    private static CommentReportHttpResponse Decided(string status)
    {
        var report = Report();
        (report.Status, report.DecidedBy, report.DecidedAt) = (status, "Ada Lovelace", ReportedAt.AddDays(1));
        return report;
    }

    private static CommentReportHttpResponse Report() => new()
    {
        Id = Guid.CreateVersion7(),
        Subject = "Trainer",
        TrainingTitle = "Event storming",
        Comment = Insult,
        Ground = "Insulting",
        ReportedAt = ReportedAt,
        Status = "Pending",
        Searches = []
    };
}
