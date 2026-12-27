using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Moq;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Trainings;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for the training form: what each of its buttons asks for, and its failure paths.
/// </summary>
/// <remarks>
/// The same form saves an unfinished draft and refuses to publish it, so what is asked follows the
/// button and not the page (ADR 0226).
/// <para>
/// The page shows the API's refusals in the API's own words when a problem document carries them.
/// These tests hold the other half of that policy: when there is no document — the API was
/// unreachable, or the failure is the page's own — the generator's sentence and the exception's
/// message belong in the console, never on screen. The trainings list had this policy and its
/// police from the start; this page received the same treatment later, and these tests are what
/// keeps it from regressing.
/// </para>
/// </remarks>
public sealed class CreateTrainingTests : ComponentTest
{
    private readonly Mock<ITrainingClient> _trainingClient = new();

    /// <summary>
    /// Create training tests.
    /// </summary>
    public CreateTrainingTests()
    {
        Services.AddSingleton(_trainingClient.Object);
    }

    /// <summary>
    /// Loading, the API was unreachable, does not show the generator's own sentence.
    /// </summary>
    [Fact]
    public void Loading_TheApiWasUnreachable_DoesNotShowTheGeneratorsOwnSentence()
    {
        // Arrange
        _trainingClient
            .Setup(client => client.GetTrainingByIdAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.Unreachable());

        // Act
        Render<CreateTraining>(parameters => parameters.Add(page => page.Id, Guid.NewGuid()));

        // Assert
        Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The training could not be loaded. Try again in a moment.");
    }

    /// <summary>
    /// Submitting, the API was unreachable, does not show the generator's own sentence.
    /// </summary>
    [Fact]
    public void Submitting_TheApiWasUnreachable_DoesNotShowTheGeneratorsOwnSentence()
    {
        // Arrange
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Unreachable());

        var page = RenderPrefilled();

        // Act
        Submit(page);

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The training could not be updated. Try again in a moment."));
    }

    /// <summary>
    /// Submitting, something else went wrong, does not turn the exception into interface copy.
    /// </summary>
    /// <remarks>
    /// Whatever this is, it is the page's own. A <see cref="InvalidOperationException"/> — or a
    /// <see cref="NullReferenceException"/> — must not become UI copy.
    /// </remarks>
    [Fact]
    public void Submitting_SomethingElseWentWrong_DoesNotTurnTheExceptionIntoInterfaceCopy()
    {
        // Arrange
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .ThrowsAsync(new InvalidOperationException("a stack detail nobody should read on screen"));

        var page = RenderPrefilled();

        // Act
        Submit(page);

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Something went wrong saving the training."));
    }

    /// <summary>
    /// Submitting, while the training is being saved, says so and refuses a second submission.
    /// </summary>
    /// <remarks>
    /// An edit carries the version it replaces (ADR 0010), so a second submission of the same form
    /// states a version the first one has already superseded and is answered with a conflict the
    /// trainer did not cause. The <c>disabled</c> the busy label announces is what refuses it —
    /// this screen has no Enter path of its own, its description being multi-line (ADR 0093).
    /// </remarks>
    [Fact]
    public async Task Submitting_WhileTheTrainingIsBeingSaved_SaysSoAndRefusesASecondSubmission()
    {
        // Arrange
        var answering = new TaskCompletionSource<TrainingHttpResponse>();

        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .Returns(answering.Task);

        var page = RenderPrefilled();

        // By either label, because the lookup must survive the flip to the busy one —
        // which is the very state this fact is about.
        var save = () => page.FindAll("button")
            .Single(button => button.TextContent.Contains("Save changes", StringComparison.Ordinal)
                || button.TextContent.Contains("Saving", StringComparison.Ordinal));
        page.WaitForState(() => !save().HasAttribute("disabled"));

        // Act
        var submitted = page.InvokeAsync(() => save().ClickAsync(new MouseEventArgs()));

        // Assert
        page.WaitForState(() => save().TextContent.Contains("Saving", StringComparison.Ordinal));
        save().HasAttribute("disabled")
            .Should().BeTrue("the version the second submission would state is the one already in flight");

        answering.SetException(ApiExceptions.Unreachable());
        await submitted;
    }

    /// <summary>
    /// The form in edit mode, prefilled by the server's answer, so every field is already valid.
    /// </summary>
    /// <remarks>
    /// Edit mode rather than DOM-driving the empty create form: the page fills itself from what
    /// the read answered, which is the least brittle way to reach a submittable state — the same
    /// reason ProfileTests renders a page that loads its own data.
    /// </remarks>
    private IRenderedComponent<CreateTraining> RenderPrefilled(
        IndicativePriceHttpResponse? indicativePrice = null, string status = "Published") =>
        RenderEditing(new TrainingHttpResponse
        {
            Id = Guid.NewGuid(),
            Title = "A valid training title",
            TrainerId = Guid.NewGuid(),
            Status = status,
            Topics = ["Programming"],
            Description = "A sentence long enough to satisfy the field.",
            Prerequisites = "A sentence long enough to satisfy the field.",
            AcquiredSkills = "A sentence long enough to satisfy the field.",
            IndicativePrice = indicativePrice
        });

    /// <summary>The form editing a training that holds a title and nothing else.</summary>
    private IRenderedComponent<CreateTraining> RenderTitleOnly(string status = "Draft") =>
        RenderEditing(new TrainingHttpResponse
        {
            Id = Guid.NewGuid(),
            Title = "Docker basics",
            TrainerId = Guid.NewGuid(),
            Status = status,
            Topics = []
        });

    private IRenderedComponent<CreateTraining> RenderEditing(TrainingHttpResponse training)
    {
        _trainingClient
            .Setup(client => client.GetTrainingByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync(new SwaggerResponse<TrainingHttpResponse>(
                200,
                new Dictionary<string, IEnumerable<string>> { ["ETag"] = ["\"v1\""] },
                training));

        return Render<CreateTraining>(parameters => parameters.Add(page => page.Id, training.Id));
    }

    private static void Submit(IRenderedComponent<CreateTraining> page) =>
        page.FindAll("button")
            .Single(button => button.TextContent.Contains("Save changes", StringComparison.Ordinal))
            .Click();

    /// <summary>
    /// Loading, the answer still on its way, says it is loading rather than showing an empty form.
    /// </summary>
    [Fact]
    public void Loading_TheAnswerStillOnItsWay_SaysItIsLoadingRatherThanShowingAnEmptyForm()
    {
        _trainingClient
            .Setup(client => client.GetTrainingByIdAsync(It.IsAny<Guid>()))
            .Returns(new TaskCompletionSource<SwaggerResponse<TrainingHttpResponse>>().Task);

        var page = Render<CreateTraining>(parameters => parameters.Add(p => p.Id, Guid.NewGuid()));

        page.Markup.Should().Contain("Loading training",
            "an empty form over a training still on its way would invite editing a blank");
    }

    /// <summary>
    /// Loading, refused with the documents own words, shows them and returns to the list.
    /// </summary>
    [Fact]
    public void Loading_RefusedWithTheDocumentsOwnWords_ShowsThemAndReturnsToTheList()
    {
        _trainingClient
            .Setup(client => client.GetTrainingByIdAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.Refused(400, "The id parameter is not a valid identifier."));

        Render<CreateTraining>(parameters => parameters.Add(p => p.Id, Guid.NewGuid()));

        Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The id parameter is not a valid identifier.",
                "the declared 400 names its own refusal, and the document's words beat ours");
    }

    /// <summary>
    /// Loading, something else went wrong, does not turn the exception into interface copy.
    /// </summary>
    [Fact]
    public void Loading_SomethingElseWentWrong_DoesNotTurnTheExceptionIntoInterfaceCopy()
    {
        _trainingClient
            .Setup(client => client.GetTrainingByIdAsync(It.IsAny<Guid>()))
            .ThrowsAsync(new InvalidOperationException("a stack detail nobody should read on screen"));

        Render<CreateTraining>(parameters => parameters.Add(p => p.Id, Guid.NewGuid()));

        Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Something went wrong loading the training.");
    }

    /// <summary>
    /// Submitting, the API accepted the edit, says so and returns to the list.
    /// </summary>
    [Fact]
    public void Submitting_TheApiAcceptedTheEdit_SaysSoAndReturnsToTheList()
    {
        var page = RenderPrefilled();

        Submit(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Should().Match<Snackbar>(snackbar =>
                snackbar.Message == "Training updated successfully!"
                && snackbar.Severity == Severity.Success));
    }

    /// <summary>
    /// Submitting, a training that suggests a price, sends it back whole, and one that suggests
    /// none sends no price rather than a free training (ADR 0125).
    /// </summary>
    /// <param name="suggests">Whether the training the page loaded suggests a price.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Submitting_SendsTheSuggestedPriceItLoaded_OrNone(bool suggests)
    {
        EditTrainingHttpRequest? sent = null;
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .Callback<Guid, string?, EditTrainingHttpRequest>((_, _, request) => sent = request)
            .ReturnsAsync((TrainingHttpResponse)null!);
        var page = RenderPrefilled(suggests
            ? new IndicativePriceHttpResponse { AmountExcludingVat = 450, VatRate = 6, AmountIncludingVat = 477 }
            : null);

        Submit(page);

        page.WaitForAssertion(() => sent.Should().NotBeNull());
        if (suggests)
        {
            sent!.IndicativePrice!.AmountExcludingVat.Should().Be(450);
            sent.IndicativePrice.VatRate.Should().Be(6, "the rate the training suggested, not the standard one");
        }
        else
        {
            sent!.IndicativePrice.Should().BeNull();
        }
    }

    /// <summary>
    /// Submitting, the answer still on its way, says it is saving so the button reads as taken.
    /// </summary>
    [Fact]
    public void Submitting_TheAnswerStillOnItsWay_SaysItIsSavingSoTheButtonReadsAsTaken()
    {
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .Returns(new TaskCompletionSource<TrainingHttpResponse>().Task);

        var page = RenderPrefilled();

        Submit(page);

        page.WaitForAssertion(() => page.Markup.Should().Contain("Saving"));
    }

    /// <summary>
    /// Typing, a field left empty, names each missing field at once.
    /// </summary>
    /// <remarks>
    /// <c>Immediate</c> validation, so the sentences appear as the values change. The training is on
    /// offer, and a published one cannot be saved without any of these.
    /// </remarks>
    [Fact]
    public void Typing_AFieldLeftEmpty_NamesEachMissingFieldAtOnce()
    {
        var page = RenderPrefilled();

        page.Find("input").Input("   ");
        foreach (var textarea in page.FindAll("textarea"))
        {
            textarea.Input("   ");
        }

        page.WaitForAssertion(() => page.Markup.Should()
            .Contain("Title is required")
            .And.Contain("Description is required")
            .And.Contain("Prerequisites is required")
            .And.Contain("Acquired skills is required"));
    }

    /// <summary>
    /// Typing, a value past its bound, answers the bound in the sentence.
    /// </summary>
    [Fact]
    public void Typing_AValuePastItsBound_AnswersTheBoundInTheSentence()
    {
        var page = RenderPrefilled();

        page.Find("input").Input(new string('x', 101));
        foreach (var textarea in page.FindAll("textarea"))
        {
            textarea.Input(new string('x', 501));
        }

        page.WaitForAssertion(() => page.Markup.Should()
            .Contain("Title cannot exceed 100 characters")
            .And.Contain("Description cannot exceed 500 characters")
            .And.Contain("Prerequisites cannot exceed 500 characters")
            .And.Contain("Acquired skills cannot exceed 500 characters"));
    }

    /// <summary>
    /// Typing, a title shorter than the floor, answers the floor in the sentence.
    /// </summary>
    [Fact]
    public void Typing_ATitleShorterThanTheFloor_AnswersTheFloorInTheSentence()
    {
        var page = RenderPrefilled();

        page.Find("input").Input("abc");

        page.WaitForAssertion(() => page.Markup.Should()
            .Contain("Title must be at least 5 characters"));
    }

    /// <summary>
    /// Loading, the training vanished, says so gently and returns to the list.
    /// </summary>
    [Fact]
    public void Loading_TheTrainingVanished_SaysSoGentlyAndReturnsToTheList()
    {
        // Arrange
        _trainingClient
            .Setup(client => client.GetTrainingByIdAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.Refused(404, "The training was not found."));

        // Act
        Render<CreateTraining>(parameters => parameters.Add(page => page.Id, Guid.NewGuid()));

        // Assert
        Shown().Should().ContainSingle()
            .Which.Should().Match<Snackbar>(snackbar =>
                snackbar.Message == "That training no longer exists."
                && snackbar.Severity == Severity.Info);
    }

    /// <summary>
    /// Submitting, somebody else edited first, warns without retrying.
    /// </summary>
    [Fact]
    public void Submitting_SomebodyElseEditedFirst_WarnsWithoutRetrying()
    {
        // Arrange
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Refused(412, "The If-Match header named a version that is not current."));

        var page = RenderPrefilled();

        // Act
        Submit(page);

        // Assert
        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Severity.Should().Be(Severity.Warning));
    }

    /// <summary>
    /// Submitting, refused with two domain errors, shows both rather than the first alone.
    /// </summary>
    [Fact]
    public void Submitting_RefusedWithTwoDomainErrors_ShowsBothRatherThanTheFirstAlone()
    {
        // Arrange
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(
                409,
                "A training with the same title already exists for this trainer.",
                "The catalog is full for this trainer."));

        var page = RenderPrefilled();

        // Act
        Submit(page);

        // Assert
        page.WaitForAssertion(() => Shown().Select(snackbar => snackbar.Message).Should().Equal(
            "A training with the same title already exists for this trainer.",
            "The catalog is full for this trainer."));
    }

    /// <summary>
    /// The row of buttons, follows from where the training stands, the one that commits last.
    /// </summary>
    /// <param name="status">Where the training stands, or nothing when it does not exist yet.</param>
    /// <param name="words">What the row reads, from left to right.</param>
    [Theory]
    [InlineData(null, "Cancel", "Save as draft", "Publish")]
    [InlineData("Draft", "Cancel", "Save draft", "Publish")]
    [InlineData("Published", "Cancel", "Take back to draft", "Save changes")]
    [InlineData("Withheld", "Cancel", "Save changes")]
    public void TheRowOfButtons_FollowsFromWhereTheTrainingStands(string? status, params string[] words)
    {
        var page = status is null ? Render<CreateTraining>() : RenderPrefilled(status: status);

        page.FindAll(".th-form-actions .mud-button-root").Select(button => button.TextContent.Trim())
            .Should().Equal(words);
        page.FindAll(".th-form-actions .mud-button-filled").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be(words[^1], "one action is the main one, and it comes last");
    }

    /// <summary>
    /// The title of the page, says where an existing training stands, and nothing for a new one.
    /// </summary>
    /// <param name="status">Where the training stands, or nothing when it does not exist yet.</param>
    /// <param name="word">What the chip says, if there is one.</param>
    /// <param name="color">The color it wears, which is the one of the list.</param>
    [Theory]
    [InlineData(null, null, null)]
    [InlineData("Draft", "Draft", "secondary")]
    [InlineData("Published", "Published", "primary")]
    [InlineData("Withheld", "Withheld", "error")]
    public void TheTitle_SaysWhereAnExistingTrainingStands(string? status, string? word, string? color)
    {
        var page = status is null ? Render<CreateTraining>() : RenderPrefilled(status: status);

        var chips = page.FindAll(".th-training-status");
        chips.Select(chip => chip.TextContent.Trim()).Should().Equal(word is null ? [] : [word]);
        chips.Should().OnlyContain(chip => chip.ClassList.Contains($"mud-chip-color-{color}"));
    }

    /// <summary>
    /// The sentence about what a draft needs, is read where a draft can be saved.
    /// </summary>
    /// <param name="status">Where the training stands, or nothing when it does not exist yet.</param>
    /// <param name="shown">Whether the page says it.</param>
    [Theory]
    [InlineData(null, true)]
    [InlineData("Draft", true)]
    [InlineData("Published", false)]
    [InlineData("Withheld", false)]
    public void WhatADraftNeeds_IsSaidWhereADraftCanBeSaved(string? status, bool shown)
    {
        var page = status is null ? Render<CreateTraining>() : RenderPrefilled(status: status);

        page.FindAll(".th-draft-help").Select(sentence => sentence.TextContent.Trim()).Should().Equal(shown
            ? ["A draft needs only a title. To publish, fill in everything but the indicative price."]
            : []);
    }

    /// <summary>
    /// Saving a new draft, with a title and nothing else, sends it as a draft without empty texts.
    /// </summary>
    [Fact]
    public void SavingANewDraft_WithOnlyATitle_SendsADraft()
    {
        var sent = CapturingCreations();
        var page = Render<CreateTraining>();
        page.Find("input").Input("Docker basics");

        page.Find(".th-training-save-draft").Click();

        page.WaitForAssertion(() => sent.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new CreateTrainingHttpRequest
            {
                Title = "Docker basics",
                Topics = [],
                Description = null,
                Prerequisites = null,
                AcquiredSkills = null,
                IndicativePrice = null,
                Status = "Draft"
            }));
        Shown().Should().ContainSingle().Which.Message.Should().Be("Draft saved.");
        CurrentPath().Should().Be("/trainings");
    }

    /// <summary>
    /// Saving a new draft, without a usable title, creates nothing and takes the reader to the title.
    /// </summary>
    /// <param name="title">What was typed.</param>
    /// <param name="sentence">What the field says.</param>
    [Theory]
    [InlineData("", "Title is required")]
    [InlineData("Dock", "Title must be at least 5 characters")]
    public void SavingANewDraft_WithoutAUsableTitle_CreatesNothing(string title, string sentence)
    {
        var sent = CapturingCreations();
        var page = Render<CreateTraining>();
        page.Find("input").Input(title);

        page.Find(".th-training-save-draft").Click();

        page.WaitForAssertion(() => page.Markup.Should().Contain(sentence));
        TheFocusIsOnTheField(page, "Title");
        MissingSentences(page).Should().BeEmpty("a draft is asked for a title and nothing else");
        sent.Should().BeEmpty();
    }

    /// <summary>
    /// Publishing a new training, once everything is written, sends it as published.
    /// </summary>
    [Fact]
    public void PublishingANewTraining_Complete_SendsItAsPublished()
    {
        var sent = CapturingCreations();
        var page = Render<CreateTraining>();
        Complete(page);

        page.Find(".th-training-publish").Click();

        page.WaitForAssertion(() => sent.Should().ContainSingle());
        sent[0].Status.Should().Be("Published");
        sent[0].Topics.Should().ContainSingle();
        sent[0].Description.Should().Be("What it is about.");
        Shown().Should().ContainSingle().Which.Message.Should().Be("Training published.");
    }

    /// <summary>
    /// Publishing, with a title and nothing else, names everything that is missing at once, takes
    /// the reader to the first of it and keeps what was typed.
    /// </summary>
    /// <remarks>
    /// The button is never gray for a missing field, because a gray button never says which. The
    /// price is optional and is not named.
    /// </remarks>
    [Fact]
    public void Publishing_WithOnlyATitle_NamesEverythingMissingAndKeepsTheTitle()
    {
        var sent = CapturingCreations();
        var page = Render<CreateTraining>();
        // Read before anything changes: bUnit forgets the reference of an element it updates.
        var topics = page.Find(".th-topics").GetAttribute("blazor:elementReference");
        page.Find("input").Input("Docker basics");
        page.Find(".th-training-publish").HasAttribute("disabled").Should().BeFalse();

        page.Find(".th-training-publish").Click();

        page.WaitForAssertion(() => MissingSentences(page).Should().Equal(EverythingMissing));
        JSInterop.VerifyFocusAsyncInvoke().Arguments[0].Should().BeOfType<ElementReference>()
            .Which.Id.Should().Be(topics);
        page.Find(".th-topics").GetAttribute("aria-describedby").Should().Be(page.Find(".th-topics-error").Id);
        page.Find("input").GetAttribute("value").Should().Be("Docker basics");
        sent.Should().BeEmpty();
        Shown().Should().BeEmpty();
    }

    /// <summary>
    /// Publishing, takes the reader to the first field that is wrong, in the order of the form.
    /// </summary>
    /// <param name="emptied">The position of the text left empty, after the title.</param>
    /// <param name="label">Its label.</param>
    [Theory]
    [InlineData(0, "Description")]
    [InlineData(1, "Prerequisites")]
    [InlineData(2, "Acquired Skills")]
    public void Publishing_OneTextMissing_TakesTheReaderToIt(int emptied, string label)
    {
        var page = RenderPrefilled(status: "Draft");
        page.FindAll("textarea:not([aria-hidden])")[emptied].Input("");

        page.Find(".th-training-publish").Click();

        TheFocusIsOnTheField(page, label);
        MissingSentences(page).Should().ContainSingle();
        NothingWasUpdated();
    }

    /// <summary>
    /// Saving a draft, after a refused publication, is not held back by what the publication asked,
    /// and nothing of it stays on screen.
    /// </summary>
    /// <remarks>
    /// The save is answered, because a wait looks again only when the page renders, and the page
    /// renders for the last time just before it sends: with an answer that never came, a wait that
    /// started before the sending never saw it (#501).
    /// </remarks>
    [Fact]
    public async Task SavingADraft_AfterARefusedPublication_LeavesNoneOfItsErrors()
    {
        var sent = CapturingEditions();
        var page = RenderTitleOnly();
        page.Find(".th-training-publish").Click();
        page.WaitForAssertion(() => MissingSentences(page).Should().Equal(EverythingMissing));

        await PressAsync(page, ".th-training-save-draft");

        page.WaitForAssertion(() => sent.Should().ContainSingle());
        sent[0].Request.Status.Should().BeNull("saving leaves the training where it stands");
        MissingSentences(page).Should().BeEmpty();
        page.FindAll("[aria-invalid=true]").Should().BeEmpty();
        page.FindAll("textarea[aria-required=true]").Should().BeEmpty();
    }

    /// <summary>
    /// Typing in a draft, a text emptied again, is not called missing.
    /// </summary>
    [Fact]
    public void TypingInADraft_ATextEmptiedAgain_IsNotCalledMissing()
    {
        var page = RenderPrefilled(status: "Draft");

        foreach (var text in page.FindAll("textarea:not([aria-hidden])"))
        {
            text.Input("");
        }

        MissingSentences(page).Should().BeEmpty();
    }

    /// <summary>
    /// Saving a draft, with a text past its bound, is refused where the text is.
    /// </summary>
    /// <remarks>
    /// Unfinished is not unlimited: whatever a draft holds obeys the usual limits. Five hundred
    /// characters are saved.
    /// </remarks>
    /// <param name="length">How long the description is.</param>
    /// <param name="saved">Whether the draft is sent.</param>
    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void SavingADraft_ATextAtItsBound_IsSaved_AndPastIt_IsNot(int length, bool saved)
    {
        var sent = CapturingEditions();
        var page = RenderTitleOnly();
        page.Find("textarea").Input(new string('x', length));

        page.Find(".th-training-save-draft").Click();

        if (saved)
        {
            page.WaitForAssertion(() => sent.Should().ContainSingle());
        }
        else
        {
            TheFocusIsOnTheField(page, "Description");
            page.Markup.Should().Contain("Description cannot exceed 500 characters");
            sent.Should().BeEmpty();
        }
    }

    /// <summary>
    /// Saving a draft, with a price nobody may ask, takes the reader to the price.
    /// </summary>
    [Fact]
    public void SavingADraft_WithAPriceOutOfBounds_TakesTheReaderToThePrice()
    {
        var sent = CapturingEditions();
        var page = RenderPrefilled(
            new IndicativePriceHttpResponse { AmountExcludingVat = 100_001, VatRate = 21, AmountIncludingVat = 121_001 },
            status: "Draft");

        page.Find(".th-training-save-draft").Click();

        page.WaitForAssertion(() => page.Markup.Should().Contain("The amount must be between 0 and 100000 euros"));
        JSInterop.VerifyFocusAsyncInvoke();
        sent.Should().BeEmpty();
    }

    /// <summary>
    /// Publishing a draft, saves its content and publishes it in one call, on the version read.
    /// </summary>
    [Fact]
    public void PublishingADraft_SavesAndPublishesInOneCall()
    {
        var sent = CapturingEditions();
        var page = RenderPrefilled(status: "Draft");
        page.Find("textarea").Input("A better description.");

        page.Find(".th-training-publish").Click();

        page.WaitForAssertion(() => sent.Should().ContainSingle());
        sent[0].Version.Should().Be("\"v1\"");
        sent[0].Request.Status.Should().Be("Published");
        sent[0].Request.Description.Should().Be("A better description.");
        _trainingClient.Verify(client => client.PublishTrainingAsync(It.IsAny<Guid>()), Times.Never);
        Shown().Should().ContainSingle().Which.Message.Should().Be("Training published.");
    }

    /// <summary>
    /// Saving a published training, asks for everything it needs, and leaves it on offer.
    /// </summary>
    /// <param name="emptied">Whether the prerequisites were emptied first.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavingAPublishedTraining_AsksForEverythingItNeeds(bool emptied)
    {
        var sent = CapturingEditions();
        var page = RenderPrefilled();
        if (emptied)
        {
            page.FindAll("textarea:not([aria-hidden])")[1].Input("");
        }

        Submit(page);

        if (emptied)
        {
            page.WaitForAssertion(() => MissingSentences(page).Should().Equal("Prerequisites is required"));
            sent.Should().BeEmpty();
        }
        else
        {
            page.WaitForAssertion(() => sent.Should().ContainSingle());
            sent[0].Request.Status.Should().BeNull("saving leaves the training where it stands");
        }
    }

    /// <summary>
    /// Saving a withheld training, unfinished, is accepted, because nobody can see it.
    /// </summary>
    [Fact]
    public void SavingAWithheldTraining_Unfinished_IsSent()
    {
        var sent = CapturingEditions();
        var page = RenderTitleOnly(status: "Withheld");

        Submit(page);

        page.WaitForAssertion(() => sent.Should().ContainSingle().Which.Request.Status.Should().BeNull());
        Shown().Should().ContainSingle().Which.Message.Should().Be("Training updated successfully!");
    }

    /// <summary>
    /// Taking a training back, once confirmed, saves the changes in progress in the draft, in one
    /// call, even with a part missing.
    /// </summary>
    [Fact]
    public void TakingBack_Confirmed_SavesTheChangesInTheDraft()
    {
        var sent = CapturingEditions();
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPrefilled();
        page.FindAll("textarea:not([aria-hidden])")[1].Input("");

        page.Find(".th-training-unpublish").Click();
        dialogs.WaitForElement(".th-unpublish-changes");
        sent.Should().BeEmpty("nothing leaves before the trainer confirms");
        dialogs.Find(".th-unpublish-confirm").Click();

        page.WaitForAssertion(() => sent.Should().ContainSingle());
        sent[0].Version.Should().Be("\"v1\"");
        sent[0].Request.Status.Should().Be("Draft");
        sent[0].Request.Prerequisites.Should().BeNull();
        _trainingClient.Verify(client => client.UnpublishTrainingAsync(It.IsAny<Guid>()), Times.Never);
        Shown().Should().ContainSingle().Which.Message.Should().StartWith("Training taken back to draft.");
    }

    /// <summary>
    /// Taking a training back, canceled, saves nothing, keeps what was typed and asks for
    /// everything again.
    /// </summary>
    [Fact]
    public void TakingBack_Canceled_SavesNothingAndKeepsWhatWasTyped()
    {
        var sent = CapturingEditions();
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPrefilled();
        page.Find("input").Input("Another title entirely");
        page.FindAll("textarea:not([aria-hidden])")[1].Input("");

        page.Find(".th-training-unpublish").Click();
        dialogs.WaitForElement(".th-unpublish-cancel").Click();

        page.WaitForAssertion(() => MissingSentences(page).Should().Equal("Prerequisites is required"));
        page.Find("input").GetAttribute("value").Should().Be("Another title entirely");
        page.Find(".th-training-status").TextContent.Trim().Should().Be("Published");
        sent.Should().BeEmpty();
        Shown().Should().BeEmpty();
    }

    /// <summary>
    /// Taking a training back, with a title no draft may carry, is refused before the question.
    /// </summary>
    [Fact]
    public void TakingBack_WithoutAUsableTitle_IsRefusedBeforeTheQuestion()
    {
        var sent = CapturingEditions();
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPrefilled();
        page.Find("input").Input("abc");

        page.Find(".th-training-unpublish").Click();

        TheFocusIsOnTheField(page, "Title");
        dialogs.FindAll(".th-unpublish-question").Should().BeEmpty();
        sent.Should().BeEmpty();
    }

    /// <summary>
    /// A suspended trainer, reads the form and can press none of its buttons but the way out.
    /// </summary>
    /// <param name="status">Where the training stands.</param>
    [Theory]
    [InlineData("Draft")]
    [InlineData("Published")]
    [InlineData("Withheld")]
    public void ASuspendedTrainer_CanSaveNothing(string status)
    {
        Standing.Setup(source => source.GetAsync())
            .ReturnsAsync(new TrainerStanding(IsSuspended: true, "Repeated breaches."));

        var page = RenderPrefilled(status: status);

        page.FindAll(".th-form-actions button").Should().NotBeEmpty()
            .And.OnlyContain(button => button.HasAttribute("disabled"));
    }

    /// <summary>
    /// An unverified trainer, creates nothing, a draft included, and still works on what they have.
    /// </summary>
    /// <param name="creates">Whether the training is a new one.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnverifiedTrainer_CreatesNothing_ADraftIncluded(bool creates)
    {
        Standing.Setup(source => source.GetAsync())
            .ReturnsAsync(new TrainerStanding(IsSuspended: false, null, IsEmailVerified: false));

        var page = creates ? Render<CreateTraining>() : RenderPrefilled(status: "Draft");

        page.FindAll(".th-form-actions button").Should().HaveCount(2)
            .And.OnlyContain(button => button.HasAttribute("disabled") == creates);
    }

    /// <summary>
    /// Refused because of the caller's own standing, says which, and the buttons follow.
    /// </summary>
    /// <remarks>
    /// The sanction fell, or the verification lapsed, while the form was open. A <c>403</c> carries
    /// no body, so the page reads the standing again.
    /// </remarks>
    /// <param name="suspended">Whether the trainer was suspended, rather than unverified.</param>
    /// <param name="sentence">What they read.</param>
    [Theory]
    [InlineData(true, "Suspended accounts cannot make changes.")]
    [InlineData(false, "We sent a verification link to your account's address. You cannot create a training, not even a draft, until you open it.")]
    public void Submitting_RefusedForTheCallersStanding_SaysWhich(bool suspended, string sentence)
    {
        _trainingClient
            .Setup(client => client.CreateTrainingAsync(It.IsAny<CreateTrainingHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Bare(403));
        Standing.Setup(source => source.RefreshAsync())
            .ReturnsAsync(new TrainerStanding(suspended, null, IsEmailVerified: suspended));
        var page = Render<CreateTraining>();
        page.Find("input").Input("Docker basics");

        page.Find(".th-training-save-draft").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(sentence));
        page.Find(".th-training-save-draft").HasAttribute("disabled").Should().BeTrue();
        page.Find("input").GetAttribute("value").Should().Be("Docker basics");
    }

    /// <summary>
    /// Refused without a reason to be found, says what was not done.
    /// </summary>
    [Fact]
    public void Submitting_RefusedWhileInGoodStanding_SaysWhatWasNotDone()
    {
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Bare(403));
        Standing.Setup(source => source.RefreshAsync()).ReturnsAsync(TrainerStanding.Active);
        var page = RenderPrefilled();

        Submit(page);

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The training could not be updated. Try again in a moment."));
    }

    /// <summary>
    /// The API unreachable, each action, says what was not done in the words of its button.
    /// </summary>
    /// <param name="button">The button pressed on a draft.</param>
    /// <param name="sentence">What the trainer reads.</param>
    [Theory]
    [InlineData(".th-training-save-draft", "The draft could not be saved. Try again in a moment.")]
    [InlineData(".th-training-publish", "The training could not be published. Try again in a moment.")]
    public void TheApiUnreachable_SaysWhatWasNotDone(string button, string sentence)
    {
        EditionsFail(ApiExceptions.Unreachable());
        var page = RenderPrefilled(status: "Draft");

        page.Find(button).Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(sentence));
        page.Find(button).HasAttribute("disabled").Should().BeFalse("the trainer can try again");
    }

    /// <summary>
    /// The API unreachable, while taking a training back, says so and keeps it published on screen.
    /// </summary>
    [Fact]
    public void TheApiUnreachable_WhileTakingBack_SaysSo()
    {
        EditionsFail(ApiExceptions.Unreachable());
        var dialogs = Render<MudDialogProvider>();
        var page = RenderPrefilled();

        page.Find(".th-training-unpublish").Click();
        dialogs.WaitForElement(".th-unpublish-confirm").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(
            "The training could not be taken back to draft. Try again in a moment."));
        page.Find(".th-training-status").TextContent.Trim().Should().Be("Published");
    }

    /// <summary>
    /// A title already used, is refused beside the title, until it is changed.
    /// </summary>
    /// <remarks>
    /// The buttons sit at the end of a long form and the title at its start, so the sentence and
    /// the focus go where the choice can be changed. Pressing again sends the same title again:
    /// only the server knows whether it is free by now.
    /// </remarks>
    [Fact]
    public async Task ATitleAlreadyUsed_IsRefusedBesideTheTitle_UntilItIsChanged()
    {
        const string sentence = "You already have a training with this title.";
        EditionsFail(ApiExceptions.DuplicateTitle(sentence));
        var page = RenderPrefilled(status: "Draft");

        page.Find(".th-training-publish").Click();

        page.WaitForAssertion(() => page.Find(".mud-input-helper-text.mud-input-error").TextContent.Should().Contain(sentence));
        TheFocusIsOnTheField(page, "Title");
        Shown().Should().ContainSingle().Which.Message.Should().Be(sentence);

        await PressAsync(page, ".th-training-save-draft");
        page.WaitForAssertion(() => _trainingClient.Verify(
            client => client.UpdateTrainingAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()),
            Times.Exactly(2)));

        await page.InvokeAsync(() => page.Find("input").InputAsync(new ChangeEventArgs { Value = "A title of my own" }));
        page.WaitForAssertion(() => page.FindAll(".mud-input-error").Should().BeEmpty());
    }

    /// <summary>
    /// A conflict, while publishing a draft, warns and keeps what was typed.
    /// </summary>
    [Fact]
    public void AConflict_WhilePublishing_WarnsAndKeepsWhatWasTyped()
    {
        EditionsFail(ApiExceptions.Refused(412, "The If-Match header named a version that is not current."));
        var page = RenderPrefilled(status: "Draft");
        page.Find("input").Input("A title of my own");

        page.Find(".th-training-publish").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().StartWith("Someone else changed this training"));
        page.Find("input").GetAttribute("value").Should().Be("A title of my own");
        page.Find(".th-training-status").TextContent.Trim().Should().Be("Draft");
    }

    /// <summary>
    /// Publishing, the answer still on its way, says so on its own button and holds the others.
    /// </summary>
    [Fact]
    public void Publishing_TheAnswerStillOnItsWay_SaysSoOnItsOwnButton()
    {
        CapturingEditions(answers: false);
        var page = RenderPrefilled(status: "Draft");

        page.Find(".th-training-publish").Click();

        page.WaitForAssertion(() => page.Find(".th-training-publish").TextContent.Trim().Should().Be("Publishing..."));
        page.Find(".th-training-save-draft").TextContent.Trim().Should().Be("Save draft");
        page.FindAll(".th-form-actions button").Should().OnlyContain(button => button.HasAttribute("disabled"));
    }

    /// <summary>
    /// The group of topics, shows the keyboard where it is when a refusal sends it there.
    /// </summary>
    [Fact]
    public void TheTopics_ShowTheFocusARefusalSendsThem()
        => Stylesheet.HasABrassFocus(".th-topics").Should().BeTrue();

    // What a form with a title alone lacks, in the order it is read.
    private static readonly string[] EverythingMissing =
    [
        "Please select at least one topic",
        "Description is required",
        "Prerequisites is required",
        "Acquired skills is required"
    ];

    // The sentences on screen that call something other than the title missing.
    private static IEnumerable<string> MissingSentences(IRenderedComponent<CreateTraining> page) =>
        page.FindAll(".th-topics-error, .mud-input-helper-text.mud-input-error")
            .Select(error => error.TextContent.Trim())
            .SelectMany(text => EverythingMissing.Where(sentence => text.Contains(sentence, StringComparison.Ordinal)));

    private void TheFocusIsOnTheField(IRenderedComponent<CreateTraining> page, string label)
    {
        var field = page.FindComponents<MudTextField<string>>().Single(field => field.Instance.Label == label);

        page.WaitForAssertion(() => JSInterop.VerifyFocusAsyncInvoke().Arguments[0].Should().BeOfType<ElementReference>()
            .Which.Id.Should().Be(field.Instance.InputReference!.ElementReference.Id));
    }

    private static void Complete(IRenderedComponent<CreateTraining> page)
    {
        page.Find("input").Input("Docker basics");
        page.Find(".th-topics .mud-chip").Click();
        page.FindAll("textarea:not([aria-hidden])")[0].Input("What it is about.");
        page.FindAll("textarea:not([aria-hidden])")[1].Input("What to know first.");
        page.FindAll("textarea:not([aria-hidden])")[2].Input("What one leaves with.");
    }

    /// <summary>
    /// Presses a button the page may still be rendering.
    /// </summary>
    /// <remarks>
    /// Found and pressed in one turn of the renderer. The page goes on rendering after what a wait
    /// saw, and a render between the two hands the press a handler that no longer exists
    /// (#501).
    /// </remarks>
    private static Task PressAsync(IRenderedComponent<CreateTraining> page, string selector) =>
        page.InvokeAsync(() => page.Find(selector).ClickAsync(new MouseEventArgs()));

    private string CurrentPath() =>
        new Uri(Services.GetRequiredService<NavigationManager>().Uri).AbsolutePath;

    private List<CreateTrainingHttpRequest> CapturingCreations()
    {
        var sent = new List<CreateTrainingHttpRequest>();
        _trainingClient
            .Setup(client => client.CreateTrainingAsync(It.IsAny<CreateTrainingHttpRequest>()))
            .Callback<CreateTrainingHttpRequest>(sent.Add)
            .ReturnsAsync(Guid.NewGuid());

        return sent;
    }

    private List<(string? Version, EditTrainingHttpRequest Request)> CapturingEditions(bool answers = true)
    {
        var sent = new List<(string? Version, EditTrainingHttpRequest Request)>();
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .Callback<Guid, string?, EditTrainingHttpRequest>((_, version, request) => sent.Add((version, request)))
            .Returns(answers
                ? Task.FromResult<TrainingHttpResponse>(null!)
                : new TaskCompletionSource<TrainingHttpResponse>().Task);

        return sent;
    }

    private void EditionsFail(Exception refusal) =>
        _trainingClient
            .Setup(client => client.UpdateTrainingAsync(
                It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()))
            .ThrowsAsync(refusal);

    private void NothingWasUpdated() =>
        _trainingClient.Verify(
            client => client.UpdateTrainingAsync(It.IsAny<Guid>(), It.IsAny<string?>(), It.IsAny<EditTrainingHttpRequest>()),
            Times.Never);
}
