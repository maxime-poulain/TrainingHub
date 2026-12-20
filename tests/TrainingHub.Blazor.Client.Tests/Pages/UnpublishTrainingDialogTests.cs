using System.Globalization;
using AwesomeAssertions;
using Bunit;
using TrainingHub.Blazor.Client.Pages.Trainings;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for the dialog that unpublishes a training.
/// </summary>
/// <remarks>
/// The trainings page substitutes <see cref="IDialogService"/> and pins what it does with the two
/// answers; until here nobody rendered the dialog itself, so its copy — rewritten by ADR 0050 to
/// stop calling a reversible act irreversible — and the two results it may close with were held by
/// nothing. Rendered through <see cref="MudDialogProvider"/>, because that is the only place a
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
    [InlineData("en", "Unpublish ‘Project Management’?", "Unpublish")]
    [InlineData("fr", "Dépublier « Project Management » ?", "Dépublier")]
    [InlineData("ru", "Снять «Project Management» с публикации?", "Снять с публикации")]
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
    /// Confirming, closes with an affirmative answer.
    /// </summary>
    [Fact]
    public async Task Confirming_ClosesWithAnAffirmativeAnswer()
    {
        // Arrange
        var (dialog, reference) = await OpenAsync();

        // Act
        dialog.FindAll("button").Single(button => button.TextContent.Trim() == "Unpublish").Click();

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

    private async Task<(IRenderedComponent<MudDialogProvider> Dialog, IDialogReference Reference)> OpenAsync()
    {
        var dialog = Render<MudDialogProvider>();
        var dialogService = Services.GetRequiredService<IDialogService>();

        var parameters = new DialogParameters<UnpublishTrainingDialog>
        {
            { component => component.TrainingTitle, Title }
        };

        var reference = await dialog.InvokeAsync(
            () => dialogService.ShowAsync<UnpublishTrainingDialog>("Unpublish training", parameters));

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
