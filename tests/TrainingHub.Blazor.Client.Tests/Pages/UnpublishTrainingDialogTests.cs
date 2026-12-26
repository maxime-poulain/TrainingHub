using System.Globalization;
using AwesomeAssertions;
using Bunit;
using TrainingHub.Blazor.Client.Pages.Trainings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for the dialog that takes a published training back to a draft.
/// </summary>
/// <remarks>
/// The list of trainings and the form raise the same dialog and read the same two answers; its
/// words are held here. They stopped calling a reversible act irreversible with ADR 0050, and say
/// what becomes of the sessions since ADR 0226. Rendered through <see cref="MudDialogProvider"/>, because that is the only place a
/// MudBlazor dialog exists.
/// </remarks>
public sealed class UnpublishTrainingDialogTests : ComponentTest
{
    private const string Title = "Project Management";

    /// <summary>
    /// Rendered, names the training and promises unpublishing is reversible.
    /// </summary>
    /// <remarks>
    /// The copy replaced "this action cannot be undone", which was true of the deletion this dialog
    /// used to confirm and is the opposite of what unpublishing means (ADR 0050). A trainer who
    /// hesitated over an irreversible button should not hesitate over this one.
    /// </remarks>
    [Fact]
    public async Task Rendered_NamesTheTraining_AndPromisesUnpublishingIsReversible()
    {
        // Act
        var (dialog, _) = await OpenAsync();

        // Assert
        dialog.Markup.Should().Contain(Title, "the trainer confirms a title, not an abstraction");
        dialog.Markup.Should().Contain("publish it again at any time",
            "unpublishing is reversible, and saying so is the point (ADR 0050)");
        dialog.Markup.Should().NotContain("cannot be undone",
            "that sentence belonged to the deletion this dialog no longer confirms");
    }

    /// <summary>The question and action use the owner's verb in every language.</summary>
    [Theory]
    [InlineData("en", "Take ‘Project Management’ back to draft?", "Take back to draft")]
    [InlineData("fr", "Repasser « Project Management » en brouillon ?", "Repasser en brouillon")]
    [InlineData("ru", "Вернуть «Project Management» в черновик?", "Вернуть в черновик")]
    public async Task Unpublishing_NamesTheTrainingAndTheAction(string culture, string question, string action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var (dialog, _) = await OpenAsync();

            dialog.Find(".th-unpublish-question").TextContent.Trim().Should().Be(question);
            dialog.Find(".th-unpublish-confirm").TextContent.Trim().Should().Be(action);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// Rendered, says what becomes of the sessions, which publishing again does not bring back.
    /// </summary>
    /// <remarks>
    /// The two halves of INT-03, and the permanence of INT-11: an empty published session is
    /// canceled, and one with participants is kept and never opens again.
    /// </remarks>
    [Fact]
    public async Task Rendered_SaysWhatBecomesOfTheSessions()
    {
        // Act
        var (dialog, _) = await OpenAsync();

        // Assert
        dialog.Find(".th-unpublish-sessions").TextContent.Trim().Should().Be(
            "Its published sessions without a participant are canceled. Those with participants are kept, " +
            "but accept nobody new, even if you publish the training again.");
    }

    /// <summary>
    /// Rendered, promises to save the changes in progress only where there are some.
    /// </summary>
    /// <param name="savesChanges">Whether the form raised the dialog, rather than the list.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Rendered_PromisesToSaveTheChanges_OnlyFromTheForm(bool savesChanges)
    {
        // Act
        var (dialog, _) = await OpenAsync(savesChanges);

        // Assert
        dialog.FindAll(".th-unpublish-changes").Select(sentence => sentence.TextContent.Trim())
            .Should().Equal(savesChanges ? ["Your changes in progress are saved in the draft."] : []);
    }

    /// <summary>
    /// Confirming, closes with an affirmative answer.
    /// </summary>
    [Fact]
    public async Task Confirming_ClosesWithAnAffirmativeAnswer()
    {
        // Arrange
        var (dialog, reference) = await OpenAsync();

        // Act
        dialog.FindAll("button").Single(button => button.TextContent.Trim() == "Take back to draft").Click();

        // Assert
        var result = await ClosedAsync(dialog, reference);

        result.Canceled.Should().BeFalse();
        result.Data.Should().Be(true, "the page reads this as permission to call the API");
    }

    /// <summary>
    /// Canceling, answers a canceled result.
    /// </summary>
    [Fact]
    public async Task Canceling_AnswersACanceledResult()
    {
        // Arrange
        var (dialog, reference) = await OpenAsync();

        // Act
        dialog.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();

        // Assert
        var result = await ClosedAsync(dialog, reference);

        result.Canceled.Should().BeTrue("backing out must not read as permission");
    }

    private async Task<(IRenderedComponent<MudDialogProvider> Dialog, IDialogReference Reference)> OpenAsync(
        bool savesChanges = false)
    {
        var dialog = Render<MudDialogProvider>();
        var dialogService = Services.GetRequiredService<IDialogService>();

        var parameters = new DialogParameters<UnpublishTrainingDialog>
        {
            { component => component.TrainingTitle, Title },
            { component => component.SavesChanges, savesChanges }
        };

        var reference = await dialog.InvokeAsync(
            () => dialogService.ShowAsync<UnpublishTrainingDialog>("Take the training back to draft", parameters));

        return (dialog, reference);
    }

    /// <remarks>
    /// The wait comes before the await, as in <c>ReasonDialogTests</c>: a dialog that never closes
    /// leaves the reference pending forever, and a hang is the worst way for a suite to go red.
    /// </remarks>
    private static async Task<DialogResult> ClosedAsync(
        IRenderedComponent<MudDialogProvider> dialog, IDialogReference reference)
    {
        dialog.WaitForAssertion(() => reference.Result.IsCompleted.Should().BeTrue());

        var result = await reference.Result;

        result.Should().NotBeNull();

        return result;
    }
}
