using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>
/// The one way a screen asks before it acts (ADR 0216).
/// </summary>
/// <remarks>
/// Where the browser really puts the focus cannot be seen here. What can be is the call MudBlazor
/// makes to put it there: the first answer or the last one.
/// </remarks>
public sealed class ConfirmationDialogTests : ComponentTest
{
    /// <summary>A question shows its words, and its answers in order with the harmless one first.</summary>
    /// <param name="no">The third answer, when the question has one.</param>
    /// <param name="answers">The answers read from left to right.</param>
    [Theory]
    [InlineData(null, "Keep it|Remove it")]
    [InlineData("Hide it", "Keep it|Hide it|Remove it")]
    public void AQuestion_ShowsItsWords_AndTheHarmlessAnswerFirst(string? no, string answers)
    {
        var (dialogs, _) = Ask(no);

        dialogs.Find(".mud-dialog-title").TextContent.Trim().Should().Be("Remove this class?");
        dialogs.Find(".mud-dialog-content").TextContent.Trim().Should().Be("Nobody will be told.");
        string.Join('|', dialogs.FindAll(".mud-dialog button").Select(button => button.TextContent.Trim())).Should().Be(answers);
    }

    /// <summary>The focus is sent to the first answer and never to the last one, which confirms.</summary>
    /// <param name="no">The third answer, when the question has one.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("Hide it")]
    public void TheFocus_OpensOnTheHarmlessAnswer(string? no)
    {
        Ask(no);

        JSInterop.Invocations.Select(call => call.Identifier).Should()
            .ContainSingle(call => call == "mudElementRef.focusInitial")
            .And.NotContain("mudElementRef.focusLast");
    }

    /// <summary>Each button gives its own answer.</summary>
    /// <param name="button">The button the person presses.</param>
    /// <param name="expected">What whoever asked reads.</param>
    [Theory]
    [InlineData(".th-confirmation-yes", true)]
    [InlineData(".th-confirmation-no", false)]
    [InlineData(".th-confirmation-cancel", null)]
    public async Task EachButton_GivesItsAnswer(string button, bool? expected)
    {
        var (dialogs, answer) = Ask("Hide it");

        await dialogs.InvokeAsync(() => dialogs.Find(button).Click());

        (await answer).Should().Be(expected);
    }

    /// <summary>Escape closes the question and answers nothing, as the button that changes nothing does.</summary>
    [Fact]
    public async Task Escape_AnswersNothing()
    {
        var (dialogs, answer) = Ask("Hide it");

        await PressEscapeAsync(dialogs);

        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().BeEmpty());
        (await answer).Should().BeNull();
    }

    /// <summary>A click outside the question backs out of it too.</summary>
    [Fact]
    public async Task AClickOutside_AnswersNothing()
    {
        var (dialogs, answer) = Ask("Hide it");

        await dialogs.InvokeAsync(() => dialogs.Find(".mud-overlay-dialog").Click());

        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().BeEmpty());
        (await answer).Should().BeNull();
    }

    private (IRenderedComponent<MudDialogProvider> Dialogs, Task<bool?> Answer) Ask(string? no)
    {
        var dialogs = Render<MudDialogProvider>();
        var answer = dialogs.InvokeAsync(() => ConfirmationDialogs.AskAsync(
            Services.GetRequiredService<IDialogService>(), "Remove this class?", "Nobody will be told.",
            yesText: "Remove it", cancelText: "Keep it", noText: no));
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-confirmation-cancel").Should().ContainSingle());

        return (dialogs, answer);
    }
}
