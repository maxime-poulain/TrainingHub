using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Catalog.Application.Changes;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using Xunit;
using Solution = TrainingHub.Architecture.Tests.Framework.Solution;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What a draft may leave out and a published training may not (ADR 0226).
/// </summary>
/// <remarks>
/// The columns of a draft are nullable, so the database no longer refuses a published training
/// without a description, and neither does the contract, which cannot know the state of the training
/// it edits. The aggregate is the only one left to ask. A unit test proves the doors that exist today;
/// these rules hold the one somebody opens tomorrow.
/// </remarks>
public sealed class TrainingDraftRules
{
    private const string Completeness = "MissingToBePublished";

    private const string FirstPublication = "FirstPublishedOn";

    private static readonly string TrainingFile = SourceTree.SourceFiles
        .Single(file => Path.GetFileName(file) == "Training.cs"
                        && file.Contains("TrainingAggregate", StringComparison.Ordinal));

    private static IReadOnlyList<MethodDeclarationSyntax> Behaviors =>
        [.. CSharpSyntaxTree.ParseText(SourceTree.ReadText(TrainingFile)).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>()];

    /// <summary>
    /// Every behavior that publishes a training, or rewrites one that may be published, asks what is
    /// missing first.
    /// </summary>
    /// <remarks>
    /// The one behavior left out writes the content of a training it is creating and never publishes
    /// it: that is a draft, and leaving parts out is what it is for.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0226",
        "a trainer keeps a training as a draft until they publish it, and a published training is always complete")]
    public void EveryBehaviorThatPublishesOrEdits_AsksWhatIsMissing() =>
        Behaviors
            .Where(behavior => Publication(behavior) is not null
                               || (Asks(behavior, "ApplyEditionAsync") is not null && !Creates(behavior)))
            .Selected("behavior of Training that publishes it or rewrites its content")
            .Where(behavior => Asks(behavior, Completeness) is not { } question
                               || question.SpanStart > (Publication(behavior)?.SpanStart
                                                        ?? Asks(behavior, "ApplyEditionAsync")!.SpanStart))
            .Select(behavior =>
                $"'{SourceTree.Relative(TrainingFile)}' lets Training.{behavior.Identifier.ValueText} publish a training, " +
                $"or edit a published one, without asking {Completeness} first. A visitor would read a training with no " +
                "description or no topic, and no column and no contract refuses it any more (ADR 0226)")
            .ShouldHold();

    /// <summary>
    /// Every publication dates the training when it is the first, and no code moves the date after.
    /// </summary>
    /// <remarks>
    /// The catalog sorts its newest trainings on this date. A plain assignment is right in a factory,
    /// where nothing was published before. Anywhere else it would put a training that comes back at
    /// the top.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0226", "the newest training is the last one published for the first time")]
    public void EveryPublication_KeepsTheDateOfTheFirst()
    {
        var undated = Behaviors
            .Where(behavior => Publication(behavior) is not null)
            .Selected("behavior of Training that publishes it")
            .Where(behavior => !Dates(behavior).Any())
            .Select(behavior =>
                $"Training.{behavior.Identifier.ValueText} publishes a training and never writes {FirstPublication}. " +
                "The catalog has no place for it among its newest trainings (ADR 0226)");

        var redated = Behaviors
            .SelectMany(behavior => Dates(behavior).Select(date => (Behavior: behavior, Date: date)))
            .Where(write => Publication(write.Behavior) is null
                            || (!write.Date.IsKind(SyntaxKind.CoalesceAssignmentExpression) && !Creates(write.Behavior)))
            .Select(write =>
                $"Training.{write.Behavior.Identifier.ValueText} writes '{write.Date}'. Only a publication writes the " +
                "first one, with ??= unless it creates the training: a training published again is back, not new (ADR 0226)");

        undated.Concat(redated).ShouldHold();
    }

    /// <summary>
    /// No draft takes the counter of the quota, so none can be refused by a full catalog.
    /// </summary>
    [Fact]
    [ArchitectureRule("0226", "a draft holds no place in the quota, and nothing limits how many there are")]
    public void NoDraft_AsksTheQuota() =>
        typeof(Training).GetMethods()
            .Where(method => method.Name == nameof(Training.CreateDraftAsync))
            .Selected("factory of a draft")
            .SelectMany(method => method.GetParameters())
            .Where(parameter => parameter.ParameterType == typeof(ITrainingCounter))
            .Select(parameter =>
                $"Training.{nameof(Training.CreateDraftAsync)} takes '{parameter.Name}', which counts the trainings of a " +
                "catalog. A trainer with ten published trainings prepares the next one as a draft (ADR 0226)")
            .ShouldHold();

    /// <summary>
    /// Only one operation saves the content of a training and moves its status, and both stacks go
    /// through it.
    /// </summary>
    /// <remarks>
    /// The order is what matters: a training leaves the catalog before its content is judged, and
    /// enters it after. Written twice, the two stacks would agree until one of them changed it.
    /// Read off the compiled calls, so a use case that edits the aggregate itself is found wherever
    /// it is written.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0226",
        "saving and moving are one operation, whose order `TrainingEdition.ApplyAsync` holds for both stacks")]
    public void OnlyTheSharedEdition_EditsATraining()
    {
        var edition = $"{typeof(TrainingEdition).FullName}.{nameof(TrainingEdition.ApplyAsync)}";

        CallersOf(nameof(Training), nameof(Training.EditAsync))
            .Selected("caller of Training.EditAsync")
            .Where(caller => caller != edition)
            .Select(caller =>
                $"{caller} edits a training without {nameof(TrainingEdition)}. The order of the edit and of the move " +
                "would be written a second time, and a refusal could save half of the two (ADR 0226)")
            .ShouldHold();

        var stacks = CallersOf(nameof(TrainingEdition), nameof(TrainingEdition.ApplyAsync));

        stacks.Should().HaveCount(2, "the edit of each stack goes through the shared edition, and nothing else does");
        CallersOf(nameof(TrainingEdition), nameof(TrainingEdition.Publishes)).Should().BeEquivalentTo(
            [.. stacks, edition],
            "the edit that takes the lock of the quota and the edition that publishes ask one question (ADR 0163, ADR 0226)");
    }

    private static IReadOnlyList<string> CallersOf(string type, string method) =>
        [.. CompiledCalls.To(Solution.Backend, type, method).Select(caller => $"{caller.Owner}.{caller.Name}")];

    /// <summary>The assignment that publishes the training, or nothing.</summary>
    private static AssignmentExpressionSyntax? Publication(MethodDeclarationSyntax behavior) =>
        Writes(behavior, "Status").FirstOrDefault(write => write.Right.ToString() == "TrainingStatus.Published");

    private static IEnumerable<AssignmentExpressionSyntax> Dates(MethodDeclarationSyntax behavior) =>
        Writes(behavior, FirstPublication);

    /// <summary>Whether the behavior is a factory, which builds the training it writes.</summary>
    private static bool Creates(MethodDeclarationSyntax behavior) =>
        behavior.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Any(creation => creation.Type.ToString() == nameof(Training));

    /// <summary>The writes of a property, on the aggregate itself or on the one a factory builds.</summary>
    private static IEnumerable<AssignmentExpressionSyntax> Writes(MethodDeclarationSyntax behavior, string property) =>
        behavior.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .Where(write => write.Left switch
            {
                IdentifierNameSyntax own => own.Identifier.ValueText == property,
                MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText == property,
                _ => false
            });

    private static InvocationExpressionSyntax? Asks(MethodDeclarationSyntax behavior, string method) =>
        behavior.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .FirstOrDefault(call => call.Expression.ToString().Split('.')[^1] == method);
}
