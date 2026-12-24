using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// How a screen asks before it acts (ADR 0216).
/// </summary>
public sealed class ConfirmationRules
{
    /// <summary>The front end, which is the only place this repository writes a screen.</summary>
    private const string WebRoot = "src/Web/";

    /// <summary>The one way to ask, and what every screen that asks names.</summary>
    private const string SharedQuestion = "ConfirmationDialogs.AskAsync(";

    /// <summary>The library's message box, called through its service or declared in markup.</summary>
    private static readonly string[] LibraryQuestions = ["ShowMessageBoxAsync", "MudMessageBox"];

    /// <summary>
    /// Every question, is asked through the shared dialog.
    /// </summary>
    /// <remarks>
    /// MudBlazor's message box moves the focus to its last button, which confirms, and ignores the
    /// options that say otherwise. It also leaves Escape without effect unless each caller asks for it. The
    /// text is read rather than the compiled calls because the box can also be declared in markup.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0216",
        "a question asked before an action opens on the answer that changes nothing, and every " +
        "screen asks it through ConfirmationDialogs.AskAsync")]
    public void EveryQuestion_IsAskedThroughTheSharedDialog()
    {
        var screens = SourceTree.AllFiles
            .Select(path => (Relative: SourceTree.Relative(path), Path: path))
            .Where(file => file.Relative.StartsWith(WebRoot, StringComparison.Ordinal)
                           && (file.Relative.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
                               || file.Relative.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            .Select(file => (file.Relative, Text: SourceTree.ReadText(file.Path)))
            .ToArray();

        screens
            .Where(screen => screen.Text.Contains(SharedQuestion, StringComparison.Ordinal))
            .Selected("screen that asks before it acts");

        screens
            .SelectMany(screen => LibraryQuestions
                .Where(name => screen.Text.Contains(name, StringComparison.Ordinal))
                .Select(name =>
                    $"{screen.Relative} names {name}. MudBlazor's message box opens on the button that " +
                    "confirms, so a second Enter carries the action out before anybody read the " +
                    $"question. Ask with {SharedQuestion}...) instead (ADR 0216)"))
            .ShouldHold();
    }
}
