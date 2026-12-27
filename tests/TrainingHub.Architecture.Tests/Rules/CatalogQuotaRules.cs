using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>Every public path that can fill a catalog must protect the same count.</summary>
public sealed class CatalogQuotaRules
{
    /// <summary>Check the transaction in each use case independently, including the transfer destination.</summary>
    /// <remarks>
    /// A creation and an edition do not always grow the catalog, since a trainer may be saving a
    /// draft. Those may go without the lock, on a condition the rule knows by name: any other one
    /// would let a publication through without waiting (ADR 0226).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0163", "catalog growth holds the receiving trainer's quota lock from the decision through the save")]
    [ArchitectureRule("0226", "an edit that publishes takes the lock of ADR 0163")]
    public void EveryCatalogIncrease_ProtectsTheReceivingTrainersQuota()
    {
        var paths = new (string File, string Method, string Trainer, string Decision)[]
        {
            ("TrainingApplicationService.cs", "CreateAsync", "trainerId", "Training.CreateAsync"),
            ("TrainingApplicationService.cs", "EditAsync", "training.TrainerId", "TrainingEdition.ApplyAsync"),
            ("TrainingApplicationService.cs", "PublishAsync", "training.TrainerId", "training.PublishAsync"),
            ("TrainingApplicationService.cs", "TransferAsync", "recipient", "TrainingTransferDomainService.TransferAsync"),
            ("CreateTrainingCommand.cs", "Handle", "trainerId", "Training.CreateAsync"),
            ("EditTrainingCommand.cs", "Handle", "training.TrainerId", "TrainingEdition.ApplyAsync"),
            ("PublishTrainingCommand.cs", "Handle", "training.TrainerId", "training.PublishAsync"),
            ("TransferTrainingCommand.cs", "Handle", "recipient", "TrainingTransferDomainService.TransferAsync")
        };

        paths.Where(path => !ProtectsQuota(path.File, path.Method, path.Trainer, path.Decision))
            .Select(path => $"{path.File} {path.Method} must lock {path.Trainer} before {path.Decision} and commit after saving, " +
                            "and may skip the lock only when it creates a draft or when TrainingEdition.Publishes says no")
            .ShouldHold();
    }

    private static bool ProtectsQuota(string file, string method, string trainer, string operation)
    {
        var source = SourceTree.SourceFiles.Single(path => Path.GetFileName(path) == file);
        var body = CSharpSyntaxTree.ParseText(SourceTree.ReadText(source)).GetRoot()
            .DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(node => node.Identifier.ValueText == method && node.Body is not null).Body!;
        var calls = body.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
        var acquire = calls.SingleOrDefault(call => call.Expression.ToString() == "trainingRepository.LockQuotaAsync");
        if (acquire is null || acquire.FirstAncestorOrSelf<LocalDeclarationStatementSyntax>() is not { } scope
            || !scope.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) || !scope.AwaitKeyword.IsKind(SyntaxKind.AwaitKeyword)
            || acquire.ArgumentList.Arguments[0].Expression.ToString() != trainer
            || !IsSkippedForADraftAlone(acquire, body))
        {
            return false;
        }

        var decision = Array.FindIndex(calls, call => call.Expression.ToString() == operation);
        var save = Array.FindIndex(calls, call => call.Expression.ToString() == "unitOfWork.SaveChangesAsync");
        var commit = Array.FindIndex(calls, call => call.Expression.ToString() ==
            scope.Declaration.Variables.Single().Identifier.ValueText + ".CommitAsync");
        return Array.IndexOf(calls, acquire) < decision && decision < save && save < commit;
    }

    /// <summary>
    /// Whether the lock is always taken, or left out for a save that publishes nothing.
    /// </summary>
    private static bool IsSkippedForADraftAlone(InvocationExpressionSyntax acquire, BlockSyntax body)
    {
        if (acquire.FirstAncestorOrSelf<ConditionalExpressionSyntax>() is not { } choice)
        {
            // Under an `if`, an `&&` or a `??` the lock would be skipped for a reason nobody reads here.
            return acquire.Parent is AwaitExpressionSyntax { Parent: EqualsValueClauseSyntax };
        }

        var condition = choice.Condition.ToString();

        return choice.WhenTrue.Contains(acquire)
            ? condition.StartsWith("TrainingEdition.Publishes(training,", StringComparison.Ordinal)
              && choice.WhenFalse.IsKind(SyntaxKind.NullLiteralExpression)
            : choice.WhenTrue.IsKind(SyntaxKind.NullLiteralExpression) && NamesADraft(condition, body);
    }

    /// <summary>
    /// Whether the condition says the training starts as a draft, itself or through a local.
    /// </summary>
    private static bool NamesADraft(string condition, BlockSyntax body)
    {
        var meaning = body.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .SingleOrDefault(local => local.Identifier.ValueText == condition)?.Initializer?.Value.ToString() ?? condition;

        return meaning is "request.Status == TrainingStatus.Draft" or "request.Status == TrainingStatus.Draft.Name";
    }
}
