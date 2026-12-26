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

/// <summary>The page a participant reviews the trainer and the training of a completed session on (ADR 0220).</summary>
public sealed class FeedbackTests : ComponentTest
{
    private static readonly DateTimeOffset ClosesAt = new(2027, 7, 14, 7, 0, 0, TimeSpan.Zero);
    private readonly Mock<IEnrollmentClient> _client = new();
    private readonly Guid _id = Guid.CreateVersion7();

    /// <summary>Register the generated client used by the member page.</summary>
    public FeedbackTests() => Services.AddSingleton(_client.Object);

    /// <summary>
    /// Before the button, the page says in the participant's language when the answer counts, who may read it, who may
    /// guess or look up its author, and how long it can be changed.
    /// </summary>
    [Theory]
    [InlineData("en", "Send my answer", "is visible as soon as you send it", "public pages", "never sees your name", "an administrator can remove your whole answer and look up", "delete it at any time")]
    [InlineData("fr", "Envoyer ma réponse", "est visible dès que vous l’envoyez", "pages publiques", "ne voit jamais votre nom", "un administrateur peut retirer toute votre réponse et retrouver", "la supprimer à tout moment")]
    [InlineData("ru", "Отправить ответ", "виден сразу после отправки", "общедоступных страницах", "никогда не видит вашего имени", "администратор может удалить весь ваш ответ и узнать", "Удалить его можно в любое время")]
    public void BeforeSending_ThePageSaysWhatBecomesOfTheAnswer(
        string culture, string send, string visible, string publicly, string trainer, string administrator, string delete)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Reading(Invited());

            var page = Open();

            page.Find(".th-feedback-notice").TextContent.Should().ContainAll(visible, publicly, trainer, administrator, delete);
            page.Find(".th-feedback-deadline").TextContent.Should().ContainAll(SessionTimes.Day(ClosesAt), SessionTimes.Time(ClosesAt));
            page.Find(".th-feedback-send").TextContent.Trim().Should().Be(send);
            page.Find(".th-feedback-training").TextContent.Should().Be("Event storming");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The training is judged against what its page announced, and the form says so.</summary>
    [Fact]
    public void TheForm_SaysWhatTheTrainingIsJudgedAgainst()
    {
        Reading(Invited());

        var page = Open();

        page.FindAll(".th-review h2").Select(title => title.TextContent).Should().Equal("Trainer", "Training");
        page.Find(".th-review-guide").TextContent.Should().ContainAll("description", "prerequisites", "topics");
    }

    /// <summary>Nothing is chosen for the participant, zero cannot be, and the button waits for both ratings.</summary>
    [Fact]
    public void NoStarIsPreselected_AndBothSubjectsAreNeeded()
    {
        Reading(Invited());
        var page = Open();

        page.FindAll(".th-review-stars label").Select(star => star.TextContent.Trim()).Should().Equal(
            Enumerable.Repeat(new[] { "1 out of 5", "2 out of 5", "3 out of 5", "4 out of 5", "5 out of 5" }, 2).SelectMany(scale => scale));
        page.FindAll(".th-review-given").Should().BeEmpty();
        page.Find(".th-feedback-send").HasAttribute("disabled").Should().BeTrue();

        Rate(page, 0, 4);
        page.Find(".th-feedback-send").HasAttribute("disabled").Should().BeTrue();
        page.FindAll(".th-feedback-incomplete").Should().ContainSingle();

        Rate(page, 1, 5);
        page.Find(".th-feedback-send").HasAttribute("disabled").Should().BeFalse();
        page.FindAll(".th-feedback-incomplete").Should().BeEmpty();
    }

    /// <summary>A first answer is sent subject by subject, a blank comment as none, and is then shown to be changed.</summary>
    [Fact]
    public void AFirstAnswer_IsSentAndThenShown()
    {
        Reading(Invited(), Invited(answered: true));
        Answering(Answer(5, "Clear and patient.", 3));
        var sent = Capturing();
        var page = Open();

        Rate(page, 0, 5);
        Rate(page, 1, 3);
        Comment(page, 0, "Clear and patient.");
        Comment(page, 1, "   ");
        page.Find(".th-feedback-send").Click();

        sent.Should().ContainSingle().Which.Should().BeEquivalentTo(new GiveFeedbackHttpRequest
        {
            Trainer = new SubjectReviewHttpRequest { Stars = 5, Comment = "Clear and patient." },
            Training = new SubjectReviewHttpRequest { Stars = 3 }
        });
        page.WaitForAssertion(() => page.FindAll(".th-feedback-answered").Should().ContainSingle());
        page.Find(".th-feedback-send").TextContent.Trim().Should().Be("Save my changes");
        page.FindAll(".th-feedback-delete").Should().ContainSingle();
        Shown().Should().ContainSingle(message => message.Severity == Severity.Success && message.Message == "Thank you, your answer has been sent.");
    }

    /// <summary>A comment stops at 1,000 characters, and its counter says how many are used.</summary>
    [Fact]
    public void AComment_CountsUpTo1000Characters()
    {
        Reading(Invited());
        var page = Open();

        Comment(page, 0, "Clear");

        page.FindAll("textarea").Should().OnlyContain(comment => comment.GetAttribute("maxlength") == "1000");
        page.FindAll(".th-review")[0].TextContent.Should().Contain("5 / 1000");
    }

    /// <summary>An answer already given fills the form, and can be changed until the closing.</summary>
    [Fact]
    public void AnAnswerAlreadyGiven_IsPrefilledAndChanged()
    {
        Reading(Invited(answered: true));
        Answering(Answer(4, "Clear.", 2, "Too short."));
        var sent = Capturing();
        var page = Open();

        page.FindAll(".th-review-given").Select(given => given.TextContent).Should().Equal("4 out of 5", "2 out of 5");
        page.FindAll("textarea").Select(comment => comment.GetAttribute("value")).Should().Equal("Clear.", "Too short.");
        page.FindAll(".th-feedback-deadline").Should().ContainSingle();

        Rate(page, 1, 3);
        page.Find(".th-feedback-send").Click();

        sent.Should().ContainSingle().Which.Should().BeEquivalentTo(new GiveFeedbackHttpRequest
        {
            Trainer = new SubjectReviewHttpRequest { Stars = 4, Comment = "Clear." },
            Training = new SubjectReviewHttpRequest { Stars = 3, Comment = "Too short." }
        });
        Shown().Should().ContainSingle(message => message.Message == "Your changes have been saved.");
    }

    /// <summary>After the closing the answer is read back, with nothing to change and still a way to delete it.</summary>
    [Fact]
    public void AfterTheClosing_TheAnswerIsReadOnly()
    {
        Reading(Invited(answered: true));
        Answering(Answer(4, "Clear.", 2, canChange: false));

        var page = Open();

        page.FindAll(".th-feedback-closed").Should().ContainSingle();
        page.FindAll(".th-review-given").Select(given => given.TextContent).Should().Equal("4 out of 5", "2 out of 5");
        page.FindAll(".th-review-comment").Select(comment => comment.TextContent).Should().Equal("Clear.", "No comment written.");
        page.FindAll("input, textarea, .th-feedback-send, .th-feedback-notice").Should().BeEmpty();
        page.FindAll(".th-feedback-delete").Should().ContainSingle();
    }

    /// <summary>
    /// A confirmed deletion empties the form while the survey is open, and leaves nothing to answer once it is closed.
    /// The question says which of the two it will be.
    /// </summary>
    [Theory]
    [InlineData(true, "You can answer again before", ".th-feedback-notice")]
    [InlineData(false, "you will not be able to answer again", ".th-feedback-none")]
    public async Task AConfirmedDeletion_RemovesTheAnswer(bool open, string consequence, string left)
    {
        Reading(Invited(answered: true), open ? Invited() : new EnrollmentHttpResponse());
        Answering(Answer(4, "Clear.", 2, canChange: open));
        _client.Setup(client => client.DeleteFeedbackAsync(_id)).Returns(Task.CompletedTask).Verifiable(Times.Once);
        var dialogs = Render<MudDialogProvider>();
        var page = Open();

        page.Find(".th-feedback-delete").Click();
        dialogs.WaitForAssertion(() => dialogs.Find(".mud-dialog-content").TextContent.Should().Contain(consequence));
        await dialogs.InvokeAsync(() => dialogs.Find(".th-confirmation-yes").Click());

        page.WaitForAssertion(() => page.FindAll(left).Should().ContainSingle());
        _client.Verify();
        page.FindAll(".th-feedback-delete, .th-review-given").Should().BeEmpty();
        page.FindAll("textarea").Should().OnlyContain(comment => string.IsNullOrEmpty(comment.GetAttribute("value")));
        Shown().Should().ContainSingle(message => message.Message == "Your answer has been deleted.");
    }

    /// <summary>Whoever backs out of the question keeps their answer.</summary>
    [Fact]
    public async Task ACanceledDeletion_KeepsTheAnswer()
    {
        Reading(Invited(answered: true));
        Answering(Answer(4, "Clear.", 2));
        var dialogs = Render<MudDialogProvider>();
        var page = Open();

        page.Find(".th-feedback-delete").Click();
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-confirmation-cancel").Should().ContainSingle());
        await dialogs.InvokeAsync(() => dialogs.Find(".th-confirmation-cancel").Click());

        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().BeEmpty());
        page.FindAll(".th-feedback-answered").Should().ContainSingle();
        _client.Verify(client => client.DeleteFeedbackAsync(It.IsAny<Guid>()), Times.Never);
    }

    /// <summary>An answer another tab deleted first is gone, which is what was asked for.</summary>
    [Fact]
    public async Task ADeletionThatCameSecond_IsNotAFailure()
    {
        Reading(Invited(answered: true), Invited());
        Answering(Answer(4, "Clear.", 2));
        _client.Setup(client => client.DeleteFeedbackAsync(_id)).ThrowsAsync(ApiExceptions.Refused(404, "Not found"));

        var page = await DeletingAsync();

        page.WaitForAssertion(() => page.FindAll(".th-feedback-answered").Should().BeEmpty());
        page.FindAll(".th-feedback-refused").Should().BeEmpty();
        Shown().Should().ContainSingle(message => message.Message == "Your answer has been deleted.");
    }

    /// <summary>A deletion that lost a race, or that nothing answered, keeps the answer and says why.</summary>
    [Theory]
    [InlineData(409, "changed at the same moment")]
    [InlineData(503, "could not be deleted")]
    public async Task ARefusedDeletion_KeepsTheAnswer(int status, string message)
    {
        Reading(Invited(answered: true));
        Answering(Answer(4, "Clear.", 2));
        _client.Setup(client => client.DeleteFeedbackAsync(_id)).ThrowsAsync(ApiExceptions.Bare(status));

        var page = await DeletingAsync();

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain(message));
        page.FindAll(".th-feedback-answered").Should().ContainSingle();
        Shown().Should().BeEmpty();
    }

    /// <summary>A refusal the participant can correct is shown in the form, which keeps what they wrote.</summary>
    [Fact]
    public void ARefusedAnswer_KeepsWhatWasWrittenAndSaysWhy()
    {
        Reading(Invited());
        Refusing(ApiExceptions.RefusedWithDomainErrors(400, "A comment has at most 1000 characters."));
        var page = Open();

        Rate(page, 0, 5);
        Rate(page, 1, 3);
        Comment(page, 0, "Clear.");
        page.Find(".th-feedback-send").Click();

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("at most 1000 characters"));
        page.FindAll("textarea")[0].GetAttribute("value").Should().Be("Clear.");
        page.FindAll(".th-review-given").Select(given => given.TextContent).Should().Equal("5 out of 5", "3 out of 5");
        page.Find(".th-feedback-send").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>A page left open past the deadline shows the refusal, and no longer the form.</summary>
    [Fact]
    public void ASurveyThatClosedMeanwhile_ShowsWhyAndRemovesTheForm()
    {
        Reading(Invited(), new EnrollmentHttpResponse());
        Refusing(ApiExceptions.RefusedWithDomainErrors(400, "This survey is closed."));
        var page = Open();

        SendRatings(page);

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("closed"));
        page.FindAll(".th-feedback-none").Should().ContainSingle();
        page.FindAll(".th-feedback-send").Should().BeEmpty();
    }

    /// <summary>A change refused because the survey closed meanwhile shows the answer that stands.</summary>
    [Fact]
    public void AChangeAfterTheClosing_ShowsTheAnswerThatStands()
    {
        Reading(Invited(answered: true));
        _client.SetupSequence(client => client.GetFeedbackAsync(_id))
            .ReturnsAsync(Answer(4, "Clear.", 2)).ReturnsAsync(Answer(4, "Clear.", 2, canChange: false));
        Refusing(ApiExceptions.RefusedWithDomainErrors(400, "This survey is closed."));
        var page = Open();

        Rate(page, 0, 1);
        page.Find(".th-feedback-send").Click();

        page.WaitForAssertion(() => page.FindAll(".th-feedback-closed").Should().ContainSingle());
        page.Find(".th-feedback-refused").TextContent.Should().Contain("closed");
        page.FindAll(".th-review-given")[0].TextContent.Should().Be("4 out of 5");
    }

    /// <summary>An enrollment or a survey that is gone saves nothing, and the page says so.</summary>
    [Fact]
    public void ASurveyThatIsGone_SaysThatNothingWasSaved()
    {
        Reading(Invited(), new EnrollmentHttpResponse());
        Refusing(ApiExceptions.Refused(404, "Not found"));
        var page = Open();

        SendRatings(page);

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("no longer exists"));
        page.FindAll(".th-feedback-none").Should().ContainSingle();
    }

    /// <summary>When another tab saved at the same time, the page says so and shows the answer that was kept.</summary>
    [Fact]
    public void AnAnswerThatLostARace_IsReplacedByTheOneThatWasKept()
    {
        Reading(Invited(), Invited(answered: true));
        Answering(Answer(2, "Too fast.", 1));
        Refusing(ApiExceptions.Refused(409, "The answer changed."));
        var page = Open();

        SendRatings(page);

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("changed at the same moment"));
        page.FindAll(".th-review-given").Select(given => given.TextContent).Should().Equal("2 out of 5", "1 out of 5");
        page.FindAll("textarea")[0].GetAttribute("value").Should().Be("Too fast.");
    }

    /// <summary>An outage while sending keeps the form, even when the page cannot be read again either.</summary>
    [Fact]
    public void AnOutageWhileSending_KeepsTheForm()
    {
        _client.SetupSequence(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(Invited()).ThrowsAsync(ApiExceptions.Unreachable());
        Refusing(ApiExceptions.Unreachable());
        var page = Open();

        SendRatings(page);

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("Try again"));
        page.FindAll(".th-review-given").Should().HaveCount(2);
        page.Find(".th-feedback-send").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>Without an invitation the page explains who is asked.</summary>
    [Fact]
    public void WithoutAnInvitation_ThePageExplainsWhoIsAsked()
    {
        Reading(new EnrollmentHttpResponse());

        Open().Find(".th-feedback-none").TextContent.Should().Contain("14 days").And.Contain("one class or more");
    }

    /// <summary>Whoever follows the link of the email with another account is told which one to use.</summary>
    [Fact]
    public void AnEnrollmentOfSomebodyElse_SaysWhichAccountToUse()
    {
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ThrowsAsync(ApiExceptions.Refused(404, "Not found"));

        var page = Open();

        page.Find(".th-feedback-not-found").TextContent.Should().Contain("the account that received the email");
        page.FindAll(".th-feedback-retry").Should().BeEmpty();
    }

    /// <summary>An answer deleted between the two reads of the page leaves the empty form.</summary>
    [Fact]
    public void AnAnswerDeletedWhileThePageOpens_LeavesTheEmptyForm()
    {
        Reading(Invited(answered: true), Invited());
        _client.Setup(client => client.GetFeedbackAsync(_id)).ThrowsAsync(ApiExceptions.Refused(404, "Not found"));

        var page = Open();

        page.FindAll(".th-review").Should().HaveCount(2);
        page.FindAll(".th-feedback-answered, .th-review-given").Should().BeEmpty();
    }

    /// <summary>A pending read shows progress, and a failed one can be tried again.</summary>
    [Fact]
    public void AFailedRead_CanBeTriedAgain()
    {
        var pending = new TaskCompletionSource<EnrollmentHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.SetupSequence(client => client.GetEnrollmentByIdAsync(_id)).Returns(pending.Task).ReturnsAsync(Invited());
        var page = Open();
        page.FindAll(".th-feedback-loading").Should().ContainSingle();

        pending.SetException(ApiExceptions.Unreachable());
        page.WaitForAssertion(() => page.FindAll(".th-feedback-failed").Should().ContainSingle());
        page.Find(".th-feedback-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-review").Should().HaveCount(2));
    }

    /// <summary>The read of an enrollment left behind never replaces the one asked for last.</summary>
    [Fact]
    public async Task AnEarlierReadThatArrivesLast_IsIgnored()
    {
        var slow = new TaskCompletionSource<EnrollmentHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).Returns(slow.Task);
        var other = Guid.CreateVersion7();
        _client.Setup(client => client.GetEnrollmentByIdAsync(other)).ReturnsAsync(Invited());
        var page = Open();
        page.Render(parameters => parameters.Add(view => view.EnrollmentId, other));

        await page.InvokeAsync(() => slow.SetResult(new EnrollmentHttpResponse { AgreedTitle = "Left behind" }));

        page.Find(".th-feedback-training").TextContent.Should().Be("Event storming");
    }

    /// <summary>
    /// ENR-120. Whoever had their answer removed reads so, and has nothing left to read, send or delete, also when it is
    /// removed while the page is open.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARemovedAnswer_IsSaidAndNothingIsLeftToDo(bool whileThePageIsOpen)
    {
        var removed = Invited(answered: true, removed: true);
        if (whileThePageIsOpen)
        {
            Reading(Invited(answered: true), removed);
            Answering(Answer(4, "Clear.", 2));
            Refusing(ApiExceptions.RefusedWithDomainErrors(400, "An administrator removed your answer."));
        }
        else
        {
            Reading(removed);
        }

        var page = Open();
        if (whileThePageIsOpen)
        {
            page.Find(".th-feedback-send").Click();
            page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("removed your answer"));
        }

        page.Find(".th-feedback-removed").TextContent.Should().Contain("You can no longer answer for this session.");
        page.FindAll("input, textarea, .th-feedback-send, .th-feedback-delete, .th-feedback-notice").Should().BeEmpty();
    }

    /// <summary>AC-ENR-100. After three warnings the form says why it takes stars alone, and sends no comment.</summary>
    [Fact]
    public void AfterThreeWarnings_TheFormTakesStarsAlone()
    {
        Reading(Invited(canComment: false));
        var sent = Capturing();
        var page = Open();

        page.Find(".th-feedback-stars-only").TextContent.Should().Contain("removed your comments three times");
        page.FindAll("textarea, .th-review-withdraw").Should().BeEmpty();
        SendRatings(page);

        sent.Should().ContainSingle().Which.Should().BeEquivalentTo(new GiveFeedbackHttpRequest
        {
            Trainer = new SubjectReviewHttpRequest { Stars = 5 },
            Training = new SubjectReviewHttpRequest { Stars = 3 }
        });
    }

    /// <summary>ENR-118. A comment written before the third warning can be left as it is or deleted, not rewritten.</summary>
    [Fact]
    public void AnEarlierComment_CanStillBeDeleted()
    {
        Reading(Invited(answered: true, canComment: false));
        Answering(Answer(4, "Clear.", 2, "Too short."));
        var sent = Capturing();
        var page = Open();
        page.FindAll(".th-review-comment").Select(comment => comment.TextContent).Should().Equal("Clear.", "Too short.");

        page.FindAll(".th-review-withdraw")[0].Click();
        page.Find(".th-feedback-send").Click();

        sent.Should().ContainSingle().Which.Should().BeEquivalentTo(new GiveFeedbackHttpRequest
        {
            Trainer = new SubjectReviewHttpRequest { Stars = 4 },
            Training = new SubjectReviewHttpRequest { Stars = 2, Comment = "Too short." }
        });
    }

    /// <summary>
    /// A comment typed before the third warning arrived is refused, and leaves the form, where it could be neither sent nor
    /// edited. The stars stay.
    /// </summary>
    [Fact]
    public void ACommentRefusedByTheThirdWarning_LeavesTheForm()
    {
        Reading(Invited(), Invited(canComment: false));
        Refusing(ApiExceptions.RefusedWithDomainErrors(400, "You can no longer write comments."));
        var page = Open();

        Comment(page, 0, "Clear.");
        SendRatings(page);

        page.WaitForAssertion(() => page.FindAll(".th-feedback-stars-only").Should().ContainSingle());
        page.Find(".th-feedback-refused").TextContent.Should().Contain("no longer write comments");
        page.FindAll("textarea, .th-review-comment").Should().BeEmpty();
        page.FindAll(".th-review-given").Select(given => given.TextContent).Should().Equal("5 out of 5", "3 out of 5");
    }

    private static EnrollmentHttpResponse Invited(bool answered = false, bool removed = false, bool canComment = true) => new()
    {
        AgreedTitle = "Event storming",
        Feedback = new FeedbackInvitationHttpResponse
        {
            ClosesAt = ClosesAt,
            Answered = answered,
            Removed = removed,
            CanComment = canComment
        }
    };

    private static FeedbackAnswerHttpResponse Answer(
        int trainer, string? trainerComment, int training, string? trainingComment = null, bool canChange = true) => new()
        {
            Trainer = new SubjectReviewHttpResponse { Stars = trainer, Comment = trainerComment },
            Training = new SubjectReviewHttpResponse { Stars = training, Comment = trainingComment },
            ClosesAt = ClosesAt,
            CanChange = canChange
        };

    // The last read is repeated, as the server would.
    private void Reading(params EnrollmentHttpResponse[] reads)
    {
        var rest = new Queue<EnrollmentHttpResponse>(reads);
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(() => rest.Count > 1 ? rest.Dequeue() : rest.Peek());
    }

    private void Answering(FeedbackAnswerHttpResponse answer)
        => _client.Setup(client => client.GetFeedbackAsync(_id)).ReturnsAsync(answer);

    private void Refusing(Exception refusal)
        => _client.Setup(client => client.GiveFeedbackAsync(_id, It.IsAny<GiveFeedbackHttpRequest>())).ThrowsAsync(refusal);

    private List<GiveFeedbackHttpRequest> Capturing()
    {
        var sent = new List<GiveFeedbackHttpRequest>();
        _client.Setup(client => client.GiveFeedbackAsync(_id, It.IsAny<GiveFeedbackHttpRequest>()))
            .Callback<Guid, GiveFeedbackHttpRequest>((_, request) => sent.Add(request))
            .Returns(Task.CompletedTask);
        return sent;
    }

    private IRenderedComponent<Feedback> Open() => Render<Feedback>(parameters => parameters.Add(view => view.EnrollmentId, _id));

    private async Task<IRenderedComponent<Feedback>> DeletingAsync()
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Open();
        page.Find(".th-feedback-delete").Click();
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-confirmation-yes").Should().ContainSingle());
        await dialogs.InvokeAsync(() => dialogs.Find(".th-confirmation-yes").Click());
        return page;
    }

    private static void SendRatings(IRenderedComponent<Feedback> page)
    {
        Rate(page, 0, 5);
        Rate(page, 1, 3);
        page.Find(".th-feedback-send").Click();
    }

    private static void Rate(IRenderedComponent<Feedback> page, int subject, int stars)
        => page.FindAll(".th-review")[subject].QuerySelectorAll("input[type=radio]")[stars - 1].Click();

    private static void Comment(IRenderedComponent<Feedback> page, int subject, string comment)
        => page.FindAll("textarea")[subject].Input(comment);
}
