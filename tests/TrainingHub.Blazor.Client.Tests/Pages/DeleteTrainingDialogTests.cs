using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Trainings;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Behavior covered for the dialog that deletes a training its owner had withdrawn (ADR 0144).
/// </summary>
/// <remarks>
/// The trainings page substitutes <see cref="IDialogService"/> and pins what it does with the two
/// answers; the dialog's own copy is held here, because it is the whole reason the dialog exists: a
/// deletion is the one act of that page nothing undoes, and it reaches into the training's sessions.
/// </remarks>
public sealed class DeleteTrainingDialogTests : ComponentTest
{
    private const string Title = "Created by mistake";

    /// <summary>
    /// Rendered, names the training, says the deletion cannot be undone, and says what it takes
    /// away from the training's sessions.
    /// </summary>
    [Fact]
    public async Task Rendered_NamesTheTraining_SaysItIsFinal_AndWhatBecomesOfItsSessions()
    {
        // Act
        var (dialog, _) = await OpenAsync();

        // Assert
        dialog.Markup.Should().Contain(Title, "the trainer confirms a title, not an abstraction");
        dialog.Find(".th-delete-irreversible").TextContent.Should().Contain("cannot be undone",
            "the sentence the withdrawal's dialog must not say is the one this dialog owes");
        dialog.Find(".th-delete-sessions").TextContent.Trim().Should().Be(
            "Its draft sessions are discarded and its published sessions nobody joined are canceled. " +
            "A session with participants is still delivered, and takes nobody new.");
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
        dialog.Find(".th-delete-confirm").Click();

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

        var parameters = new DialogParameters<DeleteTrainingDialog>
        {
            { component => component.TrainingTitle, Title }
        };

        var reference = await dialog.InvokeAsync(
            () => dialogService.ShowAsync<DeleteTrainingDialog>("Delete Training", parameters));

        return (dialog, reference);
    }

    // The wait comes before the await: a dialog that never closes leaves the reference pending
    // forever, and a hang is the worst way for a suite to go red.
    private static async Task<DialogResult> ClosedAsync(
        IRenderedComponent<MudDialogProvider> dialog, IDialogReference reference)
    {
        dialog.WaitForAssertion(() => reference.Result.IsCompleted.Should().BeTrue());

        var result = await reference.Result;

        result.Should().NotBeNull();

        return result;
    }
}
