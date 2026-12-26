using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Extensions;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>
/// The average and the comments under a public page, as anybody reads them (ADR 0223).
/// </summary>
public sealed class ReviewsTests : ComponentTest
{
    private static readonly Guid Subject = Guid.CreateVersion7();

    private readonly Mock<IReviewClient> _reviews = new();
    private readonly Mock<ICommentReportClient> _reports = new();

    /// <summary>Registers the clients of the reviews and of the reports.</summary>
    public ReviewsTests()
    {
        Services.AddSingleton(_reviews.Object);
        Services.AddSingleton(_reports.Object);
    }

    /// <summary>AC-ENR-113. The average comes with the range its ratings fall in, never with their number.</summary>
    /// <param name="range">The range the API names.</param>
    /// <param name="sentence">How it reads.</param>
    [Theory]
    [InlineData("FewerThanFive", "Fewer than 5 ratings")]
    [InlineData("FiveOrMore", "5 ratings or more")]
    [InlineData("TwentyOrMore", "20 ratings or more")]
    [InlineData("HundredOrMore", "100 ratings or more")]
    public void TheAverage_ComesWithItsRange(string range, string sentence)
    {
        Answering(ReviewSamples.Rated(1, average: 4, range: range));

        var section = RenderTraining();

        section.WaitForAssertion(() => TextOf(section, ".th-public-average").Should().Be("4.0 out of 5"));
        TextOf(section, ".th-public-range").Should().Be(sentence);
    }

    /// <summary>AC-ENR-112. Without a rating the page says so. It shows no average and no list of comments.</summary>
    [Fact]
    public void WithoutARating_ThePageSaysSo()
    {
        Answering(ReviewSamples.Nothing());

        var section = RenderTraining();

        section.WaitForAssertion(() => TextOf(section, ".th-public-no-ratings").Should()
            .Be("No ratings yet. Participants can give one when a session ends."));
        section.FindAll(".th-public-average, .th-public-comments-title, .th-public-no-comments").Should().BeEmpty();
    }

    /// <summary>Ratings that came without a word leave the average alone, over a sentence that says so.</summary>
    [Fact]
    public void RatingsWithoutAComment_SaySo()
    {
        Answering(ReviewSamples.Rated(0));

        var section = RenderTraining();

        section.WaitForAssertion(() => TextOf(section, ".th-public-no-comments").Should().Be("Nobody has written a comment yet."));
        TextOf(section, ".th-public-average").Should().Be("4.3 out of 5");
        section.FindAll(".th-public-comment").Should().BeEmpty();
    }

    /// <summary>AC-ENR-117. Up to five comments are all shown, without a page button.</summary>
    [Fact]
    public void FiveComments_AreAllShown_WithoutAPageButton()
    {
        Answering(ReviewSamples.Rated(5));

        var section = RenderTraining();

        section.WaitForAssertion(() => Comments(section).Should()
            .Equal("Comment 5", "Comment 4", "Comment 3", "Comment 2", "Comment 1"));
        section.FindComponents<MudPagination>().Should().BeEmpty();
    }

    /// <summary>
    /// AC-ENR-116. Twelve comments make three pages. Turning one shows its comments and brings the reader back to the
    /// heading above them, and the average stays.
    /// </summary>
    [Fact]
    public async Task TwelveComments_AreReadFiveAtATime()
    {
        Answering(ReviewSamples.Rated(12));
        Answering(ReviewSamples.Rated(12, page: 3), page: 3);

        var section = RenderTraining();
        section.WaitForAssertion(() => Comments(section).Should()
            .Equal("Comment 12", "Comment 11", "Comment 10", "Comment 9", "Comment 8"));
        section.FindComponent<MudPagination>().Instance.GetState(pages => pages.Count).Should().Be(3);
        section.Find(".th-public-pages").GetAttribute("aria-label").Should().Be("Pages of comments");
        JSInterop.Invocations.Should().NotContain(call => IsFocus(call), "nobody turned a page yet");

        await TurnToAsync(section, 3);

        section.WaitForAssertion(() => Comments(section).Should().Equal("Comment 2", "Comment 1"));
        section.FindComponent<MudPagination>().Instance.GetState(pages => pages.Selected).Should().Be(3);
        TextOf(section, ".th-public-average").Should().Be("4.3 out of 5");
        JSInterop.Invocations.Should().ContainSingle(call => IsFocus(call), "the reader starts at the first new comment");
    }

    /// <summary>AC-ENR-119. A trainer's page asks about the trainer, under a title of its own.</summary>
    [Fact]
    public void ATrainersPage_AsksAboutTheTrainer()
    {
        _reviews
            .Setup(client => client.GetReviewsByTrainerAsync(Subject, 1, 5))
            .ReturnsAsync(ReviewSamples.Rated(1));

        var section = Render<Reviews>(parameters => parameters.Add(component => component.TrainerId, Subject));

        section.WaitForAssertion(() => Comments(section).Should().Equal("Comment 1"));
        section.Find("h2").TextContent.Trim().Should().Be("What participants think of this trainer");
        _reviews.Verify(client => client.GetReviewsByTrainerAsync(Subject, 1, 5), Times.Once);
        _reviews.VerifyNoOtherCalls();
    }

    /// <summary>A comment is text. Markup in it is shown as it was typed, never run.</summary>
    [Fact]
    public void AComment_IsShownAsItWasTyped()
    {
        var reviews = ReviewSamples.Rated(1);
        reviews.Comments.Items[0].Text = "<b>Bold</b>\nand a second line";
        Answering(reviews);

        var section = RenderTraining();

        section.WaitForAssertion(() => section.Find(".th-review-comment").TextContent.Should().Be("<b>Bold</b>\nand a second line"));
        section.FindAll(".th-review-comment b").Should().BeEmpty();
    }

    /// <summary>While the answer is awaited the section holds its place, and no sentence says there is nothing.</summary>
    [Fact]
    public void BeforeTheAnswer_TheSectionHoldsItsPlace()
    {
        var pending = new TaskCompletionSource<PublicReviewsHttpResponse>();
        _reviews.Setup(client => client.GetReviewsByTrainingAsync(Subject, 1, 5)).Returns(pending.Task);

        var section = RenderTraining();

        section.FindAll(".th-reviews-loading").Should().ContainSingle();
        section.FindAll(".th-public-no-ratings, .th-reviews-failed").Should().BeEmpty();

        pending.SetResult(ReviewSamples.Nothing());

        section.WaitForAssertion(() => section.FindAll(".th-public-no-ratings").Should().ContainSingle());
        section.FindAll(".th-reviews-loading").Should().BeEmpty();
    }

    /// <summary>When the reviews cannot be asked for, the section says that, never that there are none.</summary>
    [Fact]
    public void AFailure_IsNotAnAbsenceOfRatings()
    {
        _reviews.Setup(client => client.GetReviewsByTrainingAsync(Subject, 1, 5)).ThrowsAsync(ApiExceptions.Unreachable());

        var section = RenderTraining();

        section.WaitForAssertion(() => section.Find(".th-reviews-failed").TextContent.Trim().Should()
            .Be("The ratings and comments could not be loaded. Try again in a moment."));
        section.FindAll(".th-public-no-ratings, .th-reviews-loading").Should().BeEmpty();
        Shown().Should().BeEmpty("the page above is still worth reading");
    }

    /// <summary>
    /// A page that cannot be read leaves the comments already on screen under a warning. The next page that answers takes
    /// the warning away.
    /// </summary>
    [Fact]
    public async Task AFailedPage_LeavesTheCommentsOnScreen_UntilAnotherOneAnswers()
    {
        Answering(ReviewSamples.Rated(12));
        Answering(ReviewSamples.Rated(12, page: 3), page: 3);
        _reviews.Setup(client => client.GetReviewsByTrainingAsync(Subject, 2, 5)).ThrowsAsync(new HttpRequestException("no route to host"));
        var section = RenderTraining();
        section.WaitForAssertion(() => Comments(section).Should().HaveCount(5));

        await TurnToAsync(section, 2);

        section.WaitForAssertion(() => section.FindAll(".th-reviews-failed").Should().ContainSingle());
        Comments(section).Should().StartWith("Comment 12");
        section.FindComponent<MudPagination>().Instance.GetState(pages => pages.Selected).Should().Be(1);

        await TurnToAsync(section, 3);

        section.WaitForAssertion(() => Comments(section).Should().Equal("Comment 2", "Comment 1"));
        section.FindAll(".th-reviews-failed").Should().BeEmpty();
    }

    /// <summary>An earlier page that answers last, or fails last, changes nothing of the one the reader asked for since.</summary>
    /// <param name="earlierFails">Whether the earlier page fails rather than answers.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEarlierPageAnsweringLast_IsDropped(bool earlierFails)
    {
        var second = new TaskCompletionSource<PublicReviewsHttpResponse>();
        Answering(ReviewSamples.Rated(12));
        _reviews.Setup(client => client.GetReviewsByTrainingAsync(Subject, 2, 5)).Returns(second.Task);
        Answering(ReviewSamples.Rated(12, page: 3), page: 3);
        var section = RenderTraining();
        section.WaitForAssertion(() => Comments(section).Should().HaveCount(5));

        var earlier = TurnToAsync(section, 2);
        await TurnToAsync(section, 3);
        if (earlierFails)
        {
            second.SetException(ApiExceptions.NotFound());
        }
        else
        {
            second.SetResult(ReviewSamples.Rated(12, page: 2));
        }

        await earlier;

        section.WaitForAssertion(() => Comments(section).Should().Equal("Comment 2", "Comment 1"));
        section.FindAll(".th-reviews-failed").Should().BeEmpty();
    }

    /// <summary>Comments deleted since the pager was drawn take their page with them, and the reader lands on the last one left.</summary>
    [Fact]
    public async Task APageThatNoLongerExists_LeadsToTheLastOne()
    {
        Answering(ReviewSamples.Rated(12));
        Answering(ReviewSamples.Rated(7, page: 3), page: 3);
        Answering(ReviewSamples.Rated(7, page: 2), page: 2);
        var section = RenderTraining();
        section.WaitForAssertion(() => Comments(section).Should().HaveCount(5));

        await TurnToAsync(section, 3);

        section.WaitForAssertion(() => Comments(section).Should().Equal("Comment 2", "Comment 1"));
        section.FindComponent<MudPagination>().Instance.GetState(pages => pages.Selected).Should().Be(2);
    }

    /// <summary>AC-ENR-114. When the training leaves the catalog while its page is open, its reviews leave the page too.</summary>
    [Fact]
    public async Task OnceTheSubjectIsNotFound_TheSectionLeavesThePage()
    {
        Answering(ReviewSamples.Rated(12));
        _reviews.Setup(client => client.GetReviewsByTrainingAsync(Subject, 2, 5)).ThrowsAsync(ApiExceptions.NotFound());
        var section = RenderTraining();
        section.WaitForAssertion(() => Comments(section).Should().HaveCount(5));

        await TurnToAsync(section, 2);

        section.WaitForAssertion(() => section.FindAll(".th-reviews").Should().BeEmpty());
    }

    /// <summary>
    /// AC-ENR-105. Each comment has its own button, described by its text. The one chosen is reported, the reader is told,
    /// and the comment stays on the page.
    /// </summary>
    [Fact]
    public async Task Reporting_NamesTheChosenComment_AndLeavesItOnThePage()
    {
        var reviews = ReviewSamples.Rated(3);
        Answering(reviews);
        var (section, dialogs) = ReportTheSecondComment();

        dialogs.WaitForAssertion(() => dialogs.Find(".th-reported-comment").TextContent.Should().Be("Comment 2"));
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudRadioGroup<string>>().Instance.ValueChanged.InvokeAsync("Insulting"));
        dialogs.WaitForAssertion(() => dialogs.Find(".th-report-send").HasAttribute("disabled").Should().BeFalse());
        dialogs.Find(".th-report-send").Click();

        section.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be("Comment reported. An administrator will read it."));
        _reports.Verify(client => client.ReportCommentAsync(
            reviews.Comments.Items[1].CommentId, It.Is<ReportCommentHttpRequest>(request => request.Ground == "Insulting")), Times.Once);
        Comments(section).Should().Equal("Comment 3", "Comment 2", "Comment 1");
        foreach (var comment in section.FindAll(".th-public-comment"))
        {
            comment.QuerySelector(".th-comment-report")!.GetAttribute("aria-describedby").Should().Be(comment.QuerySelector(".th-review-comment")!.Id);
        }
    }

    /// <summary>AC-ENR-107. A comment that was removed meanwhile leaves the page the reader is on.</summary>
    [Fact]
    public async Task ReportingACommentThatIsGone_ReadsThePageAgain()
    {
        Answering(ReviewSamples.Rated(3));
        _reports.Setup(client => client.ReportCommentAsync(It.IsAny<Guid>(), It.IsAny<ReportCommentHttpRequest>())).ThrowsAsync(ApiExceptions.NotFound());
        var (section, dialogs) = ReportTheSecondComment();
        Answering(ReviewSamples.Rated(2));

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-report-send").Should().ContainSingle());
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudRadioGroup<string>>().Instance.ValueChanged.InvokeAsync("Discriminatory"));
        dialogs.WaitForAssertion(() => dialogs.Find(".th-report-send").HasAttribute("disabled").Should().BeFalse());
        dialogs.Find(".th-report-send").Click();

        section.WaitForAssertion(() => Comments(section).Should().Equal("Comment 2", "Comment 1"));
        dialogs.Find(".th-report-leave").Click();
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-report-leave").Should().BeEmpty());
        Shown().Should().BeEmpty("nothing was reported");
    }

    // The click is not waited for: it only ends once the dialog it opens is closed.
    private (IRenderedComponent<Reviews> Section, IRenderedComponent<MudDialogProvider> Dialogs) ReportTheSecondComment()
    {
        var dialogs = Render<MudDialogProvider>();
        var section = RenderTraining();
        section.WaitForAssertion(() => section.FindAll(".th-comment-report").Should().HaveCount(3));
        section.FindAll(".th-comment-report")[1].Click();

        return (section, dialogs);
    }

    private void Answering(PublicReviewsHttpResponse reviews, int page = 1)
        => _reviews.Setup(client => client.GetReviewsByTrainingAsync(Subject, page, 5)).ReturnsAsync(reviews);

    private IRenderedComponent<Reviews> RenderTraining()
        => Render<Reviews>(parameters => parameters.Add(component => component.TrainingId, Subject));

    private static Task TurnToAsync(IRenderedComponent<Reviews> section, int page)
        => section.InvokeAsync(() => section.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(page));

    private static IEnumerable<string> Comments(IRenderedComponent<Reviews> section)
        => section.FindAll(".th-review-comment").Select(comment => comment.TextContent.Trim());

    private static string TextOf(IRenderedComponent<Reviews> section, string selector) => section.Find(selector).TextContent.Trim();

    private static bool IsFocus(JSRuntimeInvocation call) => call.Identifier == "Blazor._internal.domWrapper.focus";
}
