using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Trainings;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for the catalog of a trainer's own trainings.
/// </summary>
/// <remarks>
/// The page used to load every training in the system and hide the buttons on the ones belonging to
/// somebody else, which is not filtering: the rows had already reached the browser and anyone could
/// read them from the network tab. It now asks the server for its own — one page at a time since
/// ADR 0029, so the pager is part of the behavior: without it, everything past the first page
/// would be unreachable, which is the old unbounded read's defect wearing the new contract.
/// </remarks>
public sealed class TrainingsTests : ComponentTest
{
    private readonly Mock<ITrainingClient> _trainings = new();

    /// <summary>
    /// Trainings tests.
    /// </summary>
    public TrainingsTests()
    {
        Services.AddSingleton(_trainings.Object);

        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 0));
    }

    /// <summary>
    /// Renders, nothing published yet, offers to create the first.
    /// </summary>
    [Fact]
    public void Renders_NothingPublishedYet_OffersToCreateTheFirst()
    {
        // Act
        var page = Render<Trainings>();

        // Assert
        page.Markup.Should().Contain("No trainings yet").And.Contain("Create Training");
    }

    /// <summary>
    /// Every training leads to the sessions it is delivered in.
    /// </summary>
    [Fact]
    public void EveryTraining_LeadsToItsSessions()
    {
        var training = Training("Domain-Driven Design", "Programming");
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, training));

        var page = Render<Trainings>();

        page.WaitForAssertion(() => page.Find(".th-training-sessions").GetAttribute("href")
            .Should().Be($"/trainings/{training.Id}/sessions"));
    }

    /// <summary>
    /// Renders, trainings published, shows each with its topics.
    /// </summary>
    [Fact]
    public void Renders_TrainingsPublished_ShowsEachWithItsTopics()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 2,
                Training("Domain-Driven Design", "Programming", "Business"),
                Training("Public speaking", "Leadership")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Markup.Should().NotContain("No trainings yet");
        page.Markup.Should()
            .Contain("Domain-Driven Design").And.Contain("Public speaking")
            .And.Contain("Programming").And.Contain("Business").And.Contain("Leadership");
    }

    /// <summary>
    /// Renders, a published training, badges nothing and offers to withdraw it.
    /// </summary>
    /// <remarks>
    /// Published is what a training is unless something happened to it, so the card says nothing —
    /// a badge on every card would make the one badge that matters harder to see.
    /// </remarks>
    [Fact]
    public void Renders_APublishedTraining_BadgesNothingAndOffersToWithdrawIt()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                Training("Domain-Driven Design", "Programming")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.FindAll(".mud-chip.th-training-status").Should().BeEmpty();
        page.Markup.Should().Contain(Icons.Material.Filled.VisibilityOff);
    }

    /// <summary>
    /// Renders, a withdrawn training, says so and offers to publish it again.
    /// </summary>
    /// <remarks>
    /// The pair of buttons is what makes the lifecycle usable rather than merely modeled: a
    /// trainer who withdrew a training and thought better of it gets it back without recreating it.
    /// </remarks>
    [Fact]
    public void Renders_AWithdrawnTraining_SaysSoAndOffersToPublishItAgain()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Public speaking", "Leadership")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Find(".mud-chip.th-training-status").TextContent.Trim().Should().Be("Draft");
        page.Markup.Should().Contain(Icons.Material.Filled.Visibility);
    }

    /// <summary>
    /// Renders, a published training, keeps the default card surface.
    /// </summary>
    /// <remarks>
    /// The pair of facts below is what makes the status readable across a whole page rather than
    /// card by card. This half asserts the absence: published is the ordinary state, so its card is
    /// the one nothing was done to, and a treatment applied to every card would say nothing about
    /// any of them.
    /// </remarks>
    [Fact]
    public void Renders_APublishedTraining_KeepsTheDefaultCardSurface()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                Training("Domain-Driven Design", "Programming")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Find("div.mud-card").ClassList.Should().NotContain(RecessedSurface).And.NotContain(DraftSurface);
    }

    /// <summary>
    /// Renders, a draft, sets its card on a light brass of its own.
    /// </summary>
    /// <remarks>
    /// Asserted on the class rather than on a color, because that is what the page is allowed to
    /// say: the layout toggles dark mode and the stylesheet holds one mix per theme, so a test that
    /// pinned a hex would pin the wrong one half the time. Color is not the only
    /// signal — the sibling fact above checks the word is on the card too.
    /// </remarks>
    [Fact]
    public void Renders_ADraft_SetsItsCardOnALightBrassOfItsOwn()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Public speaking", "Leadership")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Find("div.mud-card").ClassList.Should().Contain(DraftSurface).And.NotContain(RecessedSurface);
    }

    /// <summary>
    /// Renders, a mixed page, tells the two apart card by card.
    /// </summary>
    /// <remarks>
    /// The two facts above each render one card, so either would pass against a page that gave
    /// every card the same treatment. This one is the one that fails if the status is read once for
    /// the page rather than once per training.
    /// </remarks>
    [Fact]
    public void Renders_AMixedPage_TellsTheTwoApartCardByCard()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 2,
                Training("Domain-Driven Design", "Programming"),
                WithdrawnTraining("Public speaking", "Leadership")));

        // Act
        var page = Render<Trainings>();

        // Assert
        var cards = page.FindAll("div.mud-card");
        cards.Should().HaveCount(2);
        cards[0].ClassList.Should().NotContain(DraftSurface);
        cards[1].ClassList.Should().Contain(DraftSurface);
    }

    /// <summary>
    /// Renders, a published training, offers no way to delete it.
    /// </summary>
    /// <remarks>
    /// Withdrawing is the everyday act, and a button that destroys a catalog entry does not sit
    /// beside it (ADR 0050): a training on offer is withdrawn first, so nothing a visitor can see is
    /// one click from gone (ADR 0144).
    /// </remarks>
    [Fact]
    public void Renders_APublishedTraining_OffersNoWayToDeleteIt()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                Training("Domain-Driven Design", "Programming")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.FindAll(".th-training-unpublish").Should().ContainSingle();
        page.FindAll(".th-training-delete").Should().BeEmpty();
    }

    /// <summary>
    /// Renders, a withdrawn training, offers to delete it, by a button that says what it does.
    /// </summary>
    /// <remarks>
    /// The training created by mistake had no way out of its owner's list short of calling the API
    /// by hand. The button is an icon, so its name is its label: a reader who cannot see the bin
    /// still hears what it deletes (ADR 0144).
    /// </remarks>
    [Fact]
    public void Renders_AWithdrawnTraining_OffersToDeleteIt()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Public speaking", "Leadership")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Find(".th-training-delete").GetAttribute("aria-label").Should().Be("Delete this training");
        page.Find(".th-training-delete").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>
    /// Renders, a suspended trainer, cannot reach the deletion of a withdrawn training.
    /// </summary>
    /// <remarks>
    /// A suspended trainer loses every write (ADR 0053), and the API would answer the click with a
    /// 403: the button says so before it is pressed, as the other buttons of the card do.
    /// </remarks>
    [Fact]
    public void Renders_ASuspendedTrainer_CannotReachTheDeletion()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, WithdrawnTraining("Public speaking")));
        Standing
            .Setup(source => source.GetAsync())
            .ReturnsAsync(new TrainerStanding(IsSuspended: true, "Repeated breaches."));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.WaitForAssertion(() => page.Find(".th-training-delete").HasAttribute("disabled").Should().BeTrue());
    }

    /// <summary>
    /// Deleting, asks first and deletes nothing when the dialog is backed out of.
    /// </summary>
    /// <remarks>
    /// The order is the fact worth holding: the dialog is raised with the training's title, and
    /// the API hears nothing unless it comes back confirmed. Its options say Escape closes it
    /// (ADR 0093).
    /// </remarks>
    [Fact]
    public void Deleting_AsksFirst_AndDeletesNothingWhenBackedOutOf()
    {
        // Arrange
        var dialogs = DialogAnswering(DialogResult.Cancel());
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, WithdrawnTraining("Created by mistake")));

        var page = Render<Trainings>();

        // Act
        page.Find(".th-training-delete").Click();

        // Assert
        page.WaitForAssertion(() => dialogs.Verify(
            service => service.ShowAsync<DeleteTrainingDialog>(
                "Delete Training",
                It.Is<DialogParameters>(parameters =>
                    (string)parameters[nameof(DeleteTrainingDialog.TrainingTitle)]! == "Created by mistake"),
                It.Is<DialogOptions>(options => options.CloseOnEscapeKey == true)),
            Times.Once));
        _trainings.Verify(
            client => client.DeleteTrainingAsync(It.IsAny<Guid>()),
            Times.Never,
            "the training stays until somebody confirms in the dialog");
        Shown().Should().BeEmpty();
    }

    /// <summary>
    /// Deleting, confirmed, deletes that training, says so and reads the list again.
    /// </summary>
    [Fact]
    public void Deleting_Confirmed_DeletesThatTraining_SaysSo_AndReadsTheListAgain()
    {
        // Arrange
        DialogAnswering(DialogResult.Ok(true));
        var mistake = WithdrawnTraining("Created by mistake");
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, mistake));

        var page = Render<Trainings>();

        // Act
        page.Find(".th-training-delete").Click();

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Should().Match<Snackbar>(snackbar =>
                snackbar.Message == "Training deleted." && snackbar.Severity == Severity.Success));
        _trainings.Verify(client => client.DeleteTrainingAsync(mistake.Id), Times.Once);
        _trainings.Verify(
            client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()),
            Times.AtLeast(2));
    }

    /// <summary>
    /// Deleting, the training was already gone, says so gently rather than as a failure.
    /// </summary>
    [Fact]
    public void Deleting_TheTrainingWasAlreadyGone_SaysSoGently()
    {
        // Arrange
        DialogAnswering(DialogResult.Ok(true));
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, WithdrawnTraining("Created by mistake")));
        _trainings
            .Setup(client => client.DeleteTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.Refused(404, "The training was not found."));

        var page = Render<Trainings>();

        // Act
        page.Find(".th-training-delete").Click();

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Should().Match<Snackbar>(snackbar =>
                snackbar.Message == "That training no longer exists." && snackbar.Severity == Severity.Info));
    }

    /// <summary>
    /// Deleting, the API was unreachable or something else broke, says which in a sentence of ours.
    /// </summary>
    /// <param name="unreachable">Whether the API could not be reached, rather than the page failing.</param>
    /// <param name="sentence">What the trainer reads.</param>
    [Theory]
    [InlineData(true, "The training could not be deleted. Try again in a moment.")]
    [InlineData(false, "Something went wrong; the training was not deleted.")]
    public void Deleting_Failed_SaysSoInASentenceOfOurs(bool unreachable, string sentence)
    {
        // Arrange
        DialogAnswering(DialogResult.Ok(true));
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, WithdrawnTraining("Created by mistake")));
        _trainings
            .Setup(client => client.DeleteTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(unreachable ? ApiExceptions.Unreachable() : new InvalidOperationException("Object reference not set."));

        var page = Render<Trainings>();

        // Act
        page.Find(".th-training-delete").Click();

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(sentence));
    }

    // The dialog service the page raises its questions through, answering each with one result.
    private Mock<IDialogService> DialogAnswering(DialogResult answer)
    {
        var reference = new Mock<IDialogReference>();
        reference.Setup(dialog => dialog.Result).Returns(Task.FromResult<DialogResult?>(answer));
        var dialogs = new Mock<IDialogService>();
        dialogs
            .Setup(service => service.ShowAsync<DeleteTrainingDialog>(
                It.IsAny<string>(), It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()))
            .ReturnsAsync(reference.Object);
        Services.AddSingleton(dialogs.Object);

        return dialogs;
    }

    /// <summary>
    /// Renders, asks the server for its own trainings rather than for all of them.
    /// </summary>
    /// <remarks>
    /// The whole reason this page changed. Reading the trainer separately and comparing owners in
    /// the markup is what it replaced, and nothing about the rendered page would look different if
    /// it came back. The size travels unset on purpose: the default is the server's to choose and
    /// the cap the server's to hold, so the page names only the coordinate it owns.
    /// </remarks>
    [Fact]
    public void Renders_AsksTheServerForItsOwnTrainings()
    {
        // Act
        Render<Trainings>();

        // Assert
        _trainings.Verify(client => client.GetMineAsync(1, null), Times.Once);
    }

    /// <summary>
    /// Renders, one page of trainings, shows no pager.
    /// </summary>
    [Fact]
    public void Renders_OnePageOfTrainings_ShowsNoPager()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, Training("Domain-Driven Design")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Markup.Should().NotContain("mud-pagination");
    }

    /// <summary>
    /// Walking to another page, asks the server for that page.
    /// </summary>
    [Fact]
    public void WalkingToAnotherPage_AsksTheServerForThatPage()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync((int? requested, int? _) =>
                Page(page: requested ?? 1, totalPages: 2, totalCount: 21, Training("Domain-Driven Design")));

        var page = Render<Trainings>();

        // Act
        page.FindAll("button").Single(button => button.TextContent.Trim() == "2").Click();

        // Assert
        page.WaitForAssertion(() => _trainings.Verify(client => client.GetMineAsync(2, null), Times.Once));
    }

    /// <summary>
    /// Standing past the last page, steps back onto the page that still exists.
    /// </summary>
    /// <remarks>
    /// Deleting the only training of the last page answers a page past the end — empty, with a
    /// total that no longer reaches it. Staying there would show the empty state to a trainer who
    /// still has trainings.
    /// </remarks>
    [Fact]
    public void StandingPastTheLastPage_StepsBackOntoThePageThatStillExists()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync((int? requested, int? _) => requested > 1
                ? Page(page: requested ?? 1, totalPages: 1, totalCount: 1)
                : Page(page: 1, totalPages: 2, totalCount: 21, Training("Domain-Driven Design")));

        var page = Render<Trainings>();

        // Act — the server answers page 2 empty, claiming one page in total.
        page.FindAll("button").Single(button => button.TextContent.Trim() == "2").Click();

        // Assert — the page notices and asks for the last page there is.
        page.WaitForAssertion(() => _trainings.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2)));
        page.WaitForAssertion(() => page.Markup.Should().Contain("Domain-Driven Design"));
    }

    /// <summary>
    /// Renders, the request was refused, shows the document's own words.
    /// </summary>
    [Fact]
    public void Renders_TheRequestWasRefused_ShowsTheDocumentsOwnWords()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ThrowsAsync(new ApiException<ProblemDetails>(
                "Bad Request",
                400,
                response: null,
                new Dictionary<string, IEnumerable<string>>(),
                new ProblemDetails { Title = "Bad Request", Detail = "the page number must be positive" },
                null));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("the page number must be positive"));
    }

    /// <summary>
    /// Renders, the API was unreachable, does not show the generator's own sentence.
    /// </summary>
    [Fact]
    public void Renders_TheApiWasUnreachable_DoesNotShowTheGeneratorsOwnSentence()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ThrowsAsync(new ApiException(
                "The HTTP status code of the response was not expected (503).",
                503,
                response: null,
                new Dictionary<string, IEnumerable<string>>(),
                null));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Should().Match<Snackbar>(snackbar =>
                snackbar.Message == "The trainings could not be loaded. Try again in a moment."
                && snackbar.Severity == Severity.Error));
    }

    /// <summary>
    /// Renders, something else went wrong, does not turn the exception into interface copy.
    /// </summary>
    [Fact]
    public void Renders_SomethingElseWentWrong_DoesNotTurnTheExceptionIntoInterfaceCopy()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ThrowsAsync(new InvalidOperationException("Object reference not set to an instance of an object."));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Something went wrong loading the trainings."));
    }

    /// <summary>
    /// Renders, the list still on its way, says it is loading rather than that nothing exists.
    /// </summary>
    [Fact]
    public void Renders_TheListStillOnItsWay_SaysItIsLoadingRatherThanThatNothingExists()
    {
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .Returns(new TaskCompletionSource<PagedHttpResponseOfTrainingHttpResponse>().Task);

        var page = Render<Trainings>();

        page.Markup.Should().Contain("Loading trainings",
            "an answer still on its way must not read as an empty catalog");
    }

    /// <summary>
    /// Publishing, the training vanished, says so gently and reloads the list.
    /// </summary>
    [Fact]
    public void Publishing_TheTrainingVanished_SaysSoGentlyAndReloadsTheList()
    {
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Public speaking", "Leadership")));

        _trainings
            .Setup(client => client.PublishTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.Refused(404, "The training was not found."));

        var page = Render<Trainings>();

        ClickPublish(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Should().Match<Snackbar>(snackbar =>
                snackbar.Message == "That training no longer exists."
                && snackbar.Severity == Severity.Info));
        _trainings.Verify(
            client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()),
            Times.AtLeast(2));
    }

    /// <summary>
    /// Publishing, refused with the documents own words, shows them rather than a sentence of ours.
    /// </summary>
    [Fact]
    public void Publishing_RefusedWithTheDocumentsOwnWords_ShowsThemRatherThanASentenceOfOurs()
    {
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Public speaking", "Leadership")));

        _trainings
            .Setup(client => client.PublishTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(
                409, "The training is already published."));

        var page = Render<Trainings>();

        ClickPublish(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The training is already published."));
    }

    /// <summary>
    /// Publishing, the API was unreachable, advises a retry with the sentence the caller handed over.
    /// </summary>
    [Fact]
    public void Publishing_TheApiWasUnreachable_AdvisesARetryWithTheSentenceTheCallerHandedOver()
    {
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Public speaking", "Leadership")));

        _trainings
            .Setup(client => client.PublishTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.Unreachable());

        var page = Render<Trainings>();

        ClickPublish(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The training could not be published. Try again in a moment."));
    }

    /// <summary>
    /// Publishing, something else went wrong, does not turn the exception into interface copy.
    /// </summary>
    [Fact]
    public void Publishing_SomethingElseWentWrong_DoesNotTurnTheExceptionIntoInterfaceCopy()
    {
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Public speaking", "Leadership")));

        _trainings
            .Setup(client => client.PublishTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(new InvalidOperationException("a stack detail nobody should read on screen"));

        var page = Render<Trainings>();

        ClickPublish(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Something went wrong; the training was not published."));
    }

    /// <summary>The publish button, which only a withdrawn training's card carries.</summary>
    private static void ClickPublish(IRenderedComponent<Trainings> page) =>
        page.Find(".th-training-publish").Click();

    /// <summary>
    /// Withdrawing, asks first and takes nothing away until the dialog answers.
    /// </summary>
    /// <remarks>
    /// The one lifecycle transition this page confirms, because withdrawing takes a training away
    /// from the people it was on offer to. The fact worth holding is the order: the dialog is
    /// raised, and the API hears nothing until it comes back — a button that acted first and
    /// asked afterwards would pass every other test in this file. The options it is raised with say
    /// Escape closes it (ADR 0093), which is the way out no test here can press.
    /// </remarks>
    [Fact]
    public void Withdrawing_AsksFirst_AndTakesNothingAwayUntilTheDialogAnswers()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, Training("A published training")));

        var page = Render<Trainings>();

        // Act
        page.Find(".th-training-unpublish").Click();

        // Assert
        _trainings.Verify(
            client => client.UnpublishTrainingAsync(It.IsAny<Guid>()),
            Times.Never,
            "the training stays on offer until somebody confirms in the dialog");
    }

    /// <summary>
    /// Every card, says its status in words, a published one to a screen reader alone.
    /// </summary>
    /// <remarks>
    /// The backgrounds tell the three apart for the eye. A published card keeps its present look
    /// and wears no badge, so its word is hidden from the eye and not from the ear.
    /// </remarks>
    /// <param name="status">The status the API answers.</param>
    /// <param name="word">What the card says.</param>
    /// <param name="aloudOnly">Whether only a screen reader meets the word.</param>
    [Theory]
    [InlineData("Draft", "Draft", false)]
    [InlineData("Published", "Published", true)]
    [InlineData("Withheld", "Withheld", false)]
    public void EveryCard_SaysItsStatusInWords(string status, string word, bool aloudOnly)
    {
        // Arrange
        ListAnswers(WithStatus("Public speaking", status, []));

        // Act
        var page = Render<Trainings>();

        // Assert
        var said = page.FindAll(".th-training-status").Should().ContainSingle().Which;
        said.TextContent.Trim().Should().Be(word);
        said.ClassList.Contains("th-visually-hidden").Should().Be(aloudOnly);
    }

    /// <summary>
    /// The badge of a draft, is brass, whose ink the theme chooses.
    /// </summary>
    [Fact]
    public void TheBadgeOfADraft_IsBrass()
    {
        ListAnswers(WithdrawnTraining("Public speaking"));

        var page = Render<Trainings>();

        page.Find(".th-training-status").ClassList.Should()
            .Contain("mud-chip-color-secondary").And.Contain("mud-chip-filled");
    }

    /// <summary>
    /// Every icon of a card, is named, for a screen reader and on hover.
    /// </summary>
    /// <param name="status">The status the API answers.</param>
    /// <param name="icon">The class of the button.</param>
    /// <param name="name">Its name.</param>
    [Theory]
    [InlineData("Draft", ".th-training-edit", "Edit Training")]
    [InlineData("Draft", ".th-training-publish", "Publish")]
    [InlineData("Draft", ".th-training-delete", "Delete this training")]
    [InlineData("Published", ".th-training-unpublish", "Take back to draft")]
    public void EveryIcon_IsNamed(string status, string icon, string name)
    {
        ListAnswers(WithStatus("Public speaking", status, []));

        var page = Render<Trainings>();

        page.Find(icon).GetAttribute("aria-label").Should().Be(name);
        page.Find(icon).GetAttribute("title").Should().Be(name);
    }

    /// <summary>
    /// Publishing an incomplete draft, shows everything it lacks on its own card, with the way to
    /// the form.
    /// </summary>
    /// <remarks>
    /// The API names every missing part at once, in the reader's language. The list is not read
    /// again: the draft is what it was, and the button that was pressed keeps the focus.
    /// </remarks>
    [Fact]
    public void Publishing_AnIncompleteDraft_ShowsEverythingItLacksWithTheWayToTheForm()
    {
        // Arrange
        var draft = WithdrawnTraining("Docker basics");
        ListAnswers(Training("Domain-Driven Design"), draft);
        _trainings
            .Setup(client => client.PublishTrainingAsync(draft.Id))
            .ThrowsAsync(ApiExceptions.TrainingIncomplete());
        var page = Render<Trainings>();

        // Act
        ClickPublish(page);

        // Assert
        page.WaitForAssertion(() => page.FindAll(".th-training-incomplete li").Select(item => item.TextContent)
            .Should().Equal(ApiExceptions.EverythingATrainingMayLack));
        page.FindAll("div.mud-card")[1].QuerySelector(".th-training-incomplete")!.GetAttribute("role").Should().Be("alert");
        page.Find(".th-training-complete").GetAttribute("href").Should().Be($"/trainings/edit/{draft.Id}");
        Shown().Should().BeEmpty("a toast would leave before a list is read");
        _trainings.Verify(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()), Times.Once);
    }

    /// <summary>
    /// Publishing again, once the draft was completed elsewhere, takes the refusal away.
    /// </summary>
    [Fact]
    public void Publishing_AfterARefusal_TakesTheRefusalAway()
    {
        // Arrange
        ListAnswers(WithdrawnTraining("Docker basics"));
        _trainings
            .SetupSequence(client => client.PublishTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.TrainingIncomplete())
            .Returns(Task.CompletedTask);
        var page = Render<Trainings>();
        ClickPublish(page);
        page.WaitForElement(".th-training-incomplete");

        // Act
        ClickPublish(page);

        // Assert
        page.WaitForAssertion(() => page.FindAll(".th-training-incomplete").Should().BeEmpty());
        Shown().Should().ContainSingle().Which.Message.Should().Be("Training published.");
    }

    /// <summary>
    /// Taking a training back, once confirmed, tells the API and says so in the button's words.
    /// </summary>
    /// <remarks>
    /// Through the real dialog, which the list raises without promising to save anything: there is
    /// nothing in progress here.
    /// </remarks>
    [Fact]
    public void TakingBack_Confirmed_TellsTheApiAndSaysSo()
    {
        // Arrange
        var training = Training("Domain-Driven Design");
        ListAnswers(training);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Trainings>();

        // Act
        page.Find(".th-training-unpublish").Click();
        dialogs.WaitForElement(".th-unpublish-confirm");
        dialogs.FindAll(".th-unpublish-changes").Should().BeEmpty();
        dialogs.Find(".th-unpublish-confirm").Click();

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(
            "Training taken back to draft. It stays in your list and can be published again."));
        _trainings.Verify(client => client.UnpublishTrainingAsync(training.Id), Times.Once);
    }

    /// <summary>
    /// The stylesheet, mixes a draft's brass from the theme and holds the dark share under the
    /// green's floor.
    /// </summary>
    /// <remarks>
    /// 14% is computed: the green text reads at 4.64:1 on it, and one more step falls under 4.5:1.
    /// </remarks>
    [Fact]
    public void TheStylesheet_MixesTheBrassOfADraftFromTheTheme()
    {
        Stylesheet.ShareOfBrass(".th-training-draft").Should().Be(18);
        Stylesheet.ShareOfBrass(":root[data-theme=\"dark\"] .th-training-draft").Should().BeInRange(1, 14);
    }

    private void ListAnswers(params TrainingHttpResponse[] trainings) =>
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: trainings.Length, trainings));

    private static PagedHttpResponseOfTrainingHttpResponse Page(
        int page,
        int totalPages,
        int totalCount,
        params TrainingHttpResponse[] trainings) =>
        new()
        {
            Items = [.. trainings],
            Page = page,
            PageSize = 20,
            TotalCount = totalCount,
            TotalPages = totalPages,
            HasNextPage = page < totalPages,
            HasPreviousPage = page > 1
        };

    /// <summary>
    /// Publishing, refused because the caller was suspended, says that rather than blaming ownership.
    /// </summary>
    /// <remarks>
    /// Two refusals wear this status now, and since ADR 0053 the commonest by far is the caller's
    /// own standing. A <c>403</c> carries no body by design, so which one it is cannot be read out
    /// of the response — it is read back from the surface the sanction leaves open. Telling a
    /// suspended trainer that their own training belongs to somebody else is the wrong sentence
    /// twice over.
    /// </remarks>
    [Fact]
    public void Publishing_RefusedBecauseTheCallerWasSuspended_SaysThatRatherThanBlamingOwnership()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithdrawnTraining("Domain-Driven Design", "Programming")));

        _trainings
            .Setup(client => client.PublishTrainingAsync(It.IsAny<Guid>()))
            .ThrowsAsync(new ApiException(
                "Forbidden", 403, "", new Dictionary<string, IEnumerable<string>>(), null));

        Standing
            .Setup(source => source.RefreshAsync())
            .ReturnsAsync(new TrainerStanding(IsSuspended: true, "Repeated breaches."));

        var page = Render<Trainings>();

        // Act
        ClickPublish(page);

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Suspended accounts cannot make changes."));
    }

    /// <summary>
    /// Renders, a withheld training, names the state and the reason for it.
    /// </summary>
    /// <remarks>
    /// The state ADR 0052 created and left mute on this surface. Rendered as a draft it would tell
    /// its owner that something happened and not what, and the two are not the same thing:
    /// withdrawn is a decision they took, withheld is one taken from them.
    /// </remarks>
    [Fact]
    public void Renders_AWithheldTraining_NamesTheStateAndTheReasonForIt()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithheldTraining("Domain-Driven Design", "Plagiarized material.")));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Markup.Should().Contain("Withheld").And.Contain("Plagiarized material.");
        page.Find(".th-training-status").TextContent.Trim().Should().Be("Withheld");
        page.Find("div.mud-card").ClassList.Should().Contain(RecessedSurface).And.NotContain(DraftSurface);
    }

    /// <summary>
    /// Renders, a withheld training, offers no lifecycle button and keeps the edit one.
    /// </summary>
    /// <remarks>
    /// Both doors are shut on the aggregate — <c>PublishAsync</c> and <c>Unpublish</c> each refuse a
    /// withheld training by name (ADR 0052) — so a lifecycle button here could only ever earn a
    /// <c>400</c>. Editing stays, because the domain does not refuse it and a trainer asked to
    /// correct what was reported has to be able to: taking that button away would be the interface
    /// inventing a rule the model does not hold.
    /// </remarks>
    [Fact]
    public void Renders_AWithheldTraining_OffersNoLifecycleButtonAndKeepsTheEditOne()
    {
        // Arrange
        var withheld = WithheldTraining("Domain-Driven Design", "Plagiarized material.");

        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, withheld));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Markup.Should().Contain($"/trainings/edit/{withheld.Id}");
        page.Markup.Should().Contain("Taken out of your hands");
        page.FindAll("button").Should().BeEmpty("a withheld training offers no action of its own");
    }

    /// <summary>
    /// The controls of a card, whatever its status, go to the next line rather than being cut.
    /// </summary>
    /// <remarks>
    /// The sentence of a withheld training squeezed "Sessions" until its icon and the end of its word
    /// were hidden, and a draft's four buttons did the same in a narrow card (#494). No layout is
    /// computed here, so what is read is the rule that lets the row wrap, and that every row wears it.
    /// </remarks>
    [Theory]
    [InlineData("Published")]
    [InlineData("Draft")]
    [InlineData("Withheld")]
    public void TheControlsOfACard_WrapRatherThanBeingCut(string status)
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1,
                WithStatus("Domain-Driven Design", status, [])));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.Find(".th-training-sessions").ParentElement!.ClassList.Should().Contain("th-training-actions");
        Stylesheet.Wraps(".th-training-actions").Should().BeTrue();
    }

    /// <summary>
    /// The button that deletes a draft, keeps to the far end of the card, alone on its line included.
    /// </summary>
    [Fact]
    public void Renders_ADraft_HoldsItsDeletionAtTheFarEndOfTheCard()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(Page(page: 1, totalPages: 1, totalCount: 1, WithdrawnTraining("Domain-Driven Design")));

        // Act
        var page = Render<Trainings>();

        // Assert
        var delete = page.Find(".th-training-delete");
        delete.ClassList.Should().Contain("ms-auto", "a spacer would stay behind on the line above");
        delete.ParentElement!.LastElementChild!.ClassList.Should().Contain("th-training-delete");
    }

    // MudBlazor's own utility for the theme's recessed surface, which resolves to
    // --mud-palette-background-gray and therefore follows the layout's dark mode toggle. Named
    // once so the page and its tests cannot drift onto two different words for one decision.
    private const string RecessedSurface = "mud-background-gray";

    // The light brass of a draft, which app.css mixes from the theme's own variables (ADR 0226).
    private const string DraftSurface = "th-training-draft";

    private static TrainingHttpResponse Training(string title, params string[] topics) =>
        WithStatus(title, "Published", topics);

    private static TrainingHttpResponse WithdrawnTraining(string title, params string[] topics) =>
        WithStatus(title, "Draft", topics);

    // Its own builder rather than a status passed in, for the reason the comment below gives about
    // overload resolution — and because a withheld training without its reason is not a case this
    // suite has any use for.
    private static TrainingHttpResponse WithheldTraining(string title, string reason)
    {
        var training = WithStatus(title, "Withheld", []);
        training.WithholdingReason = reason;

        return training;
    }

    // Not an overload of Training: two methods differing only by a leading string let overload
    // resolution bind the first topic as the status, and the test that caught it did so by
    // rendering a "Draft" badge on a training nobody had withdrawn.
    private static TrainingHttpResponse WithStatus(string title, string status, string[] topics) =>
        new()
        {
            Id = Guid.NewGuid(),
            Title = title,
            Topics = [.. topics],
            Status = status
        };

    /// <summary>
    /// Renders, refused field by field, shows every field message rather than the generic title.
    /// </summary>
    /// <remarks>
    /// The other envelope: a model-binding refusal is <c>ValidationProblemDetails</c>, whose
    /// <c>detail</c> is null and whose title says only that something failed. The field messages
    /// under <c>errors</c> are what a person can act on.
    /// </remarks>
    [Fact]
    public void Renders_RefusedFieldByField_ShowsEveryFieldMessage()
    {
        // Arrange
        _trainings
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ThrowsAsync(ApiExceptions.RefusedWithFieldErrors(
                ("Page", new[] { "The page number must be positive." }),
                ("Size", new[] { "The page size is capped at fifty." })));

        // Act
        var page = Render<Trainings>();

        // Assert
        page.WaitForAssertion(() => Shown().Select(snackbar => snackbar.Message).Should().Equal(
            "The page number must be positive.",
            "The page size is capped at fifty."));
    }
}
