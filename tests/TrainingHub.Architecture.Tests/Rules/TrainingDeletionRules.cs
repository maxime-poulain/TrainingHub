using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// How the front end reaches the one act on a training nothing undoes (ADR 0144).
/// </summary>
/// <remarks>
/// A deletion removes the training and is answered in every one of its sessions (ADR 0118), so the
/// screen owes its reader two sentences before the act: that it is final, and what it takes away.
/// What a source can show is that no screen deletes without raising the dialog that says them, and
/// that the dialog still says both. On which card the button sits is a branch of a screen, and the
/// bUnit tests the record names hold that.
/// </remarks>
public sealed class TrainingDeletionRules
{
    /// <summary>The front end, which is the only place this repository writes a screen.</summary>
    private const string WebRoot = "src/Web/";

    /// <summary>The call that deletes a training, as the generated client names it.</summary>
    private const string TheDeletion = "DeleteTrainingAsync(";

    /// <summary>What a screen builds to raise the dialog, which no other question takes.</summary>
    private const string TheDialogsParameters = "DialogParameters<DeleteTrainingDialog>";

    /// <summary>The dialog, and the two sentences it owes.</summary>
    private const string TheDialog =
        "src/Web/TrainingHub.Blazor.Client/Pages/Trainings/DeleteTrainingDialog.razor";

    private static readonly string[] TheSentencesItOwes =
    [
        "L[\"DeleteExplanation\"]",
        "L[\"DeleteSessionsExplanation\"]"
    ];

    /// <summary>
    /// No screen, deletes a training without saying what it takes away.
    /// </summary>
    [Fact]
    [ArchitectureRule("0144",
        "a trainer deletes a training from the list of their own only once it is withdrawn, and " +
        "only through a dialog that says the deletion is final and what it takes from the " +
        "training's sessions")]
    public void NoScreen_DeletesATrainingWithoutSayingWhatItTakesAway() =>
        SourceTree.AllFiles
            .Select(path => (Relative: SourceTree.Relative(path), Text: Read(path)))
            .Where(file => file.Relative.StartsWith(WebRoot, StringComparison.Ordinal)
                           && file.Text.Contains(TheDeletion, StringComparison.Ordinal))
            .Selected("screen that deletes a training")
            .Where(file => !file.Text.Contains(TheDialogsParameters, StringComparison.Ordinal))
            .Select(file =>
                $"{file.Relative} calls DeleteTrainingAsync and never raises DeleteTrainingDialog. " +
                "A deletion is final and is answered in every session of the training, and the " +
                "dialog is where the trainer reads that before the act (ADR 0144)")
            .Concat(TheSentencesItOwes
                .Where(sentence => !SourceTree.ReadText(Absolute(TheDialog)).Contains(sentence, StringComparison.Ordinal))
                .Select(sentence =>
                    $"{TheDialog} no longer asks for {sentence}. The dialog owes two sentences " +
                    "before a deletion: that it cannot be undone, and what becomes of the " +
                    "training's sessions (ADR 0144)"))
            .ShouldHold();

    /// <summary>A screen's text, and nothing for a file that is not one.</summary>
    private static string Read(string path) =>
        path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            ? SourceTree.ReadText(path)
            : string.Empty;

    private static string Absolute(string relative) =>
        Path.Combine(SourceTree.RepositoryRoot, relative.Replace('/', Path.DirectorySeparatorChar));
}
