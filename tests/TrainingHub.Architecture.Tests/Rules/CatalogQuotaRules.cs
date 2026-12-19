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
    [Fact]
    [ArchitectureRule("0163", "catalog growth holds the receiving trainer's quota lock from the decision through the save")]
    public void EveryCatalogIncrease_ProtectsTheReceivingTrainersQuota()
    {
        var paths = new (string File, string Method, string Trainer, string Decision)[]
        {
            ("TrainingApplicationService.cs", "CreateAsync", "trainerId", "Training.CreateAsync"),
            ("TrainingApplicationService.cs", "PublishAsync", "training.TrainerId", "training.PublishAsync"),
            ("TrainingApplicationService.cs", "TransferAsync", "recipient", "TrainingTransferDomainService.TransferAsync"),
            ("CreateTrainingCommand.cs", "Handle", "trainerId", "Training.CreateAsync"),
            ("PublishTrainingCommand.cs", "Handle", "training.TrainerId", "training.PublishAsync"),
            ("TransferTrainingCommand.cs", "Handle", "recipient", "TrainingTransferDomainService.TransferAsync")
        };

        paths.Where(path => !ProtectsQuota(path.File, path.Method, path.Trainer, path.Decision))
            .Select(path => $"{path.File} {path.Method} must lock {path.Trainer} before {path.Decision} and commit after saving")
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
            || acquire.ArgumentList.Arguments[0].Expression.ToString() != trainer)
        {
            return false;
        }

        var decision = Array.FindIndex(calls, call => call.Expression.ToString() == operation);
        var save = Array.FindIndex(calls, call => call.Expression.ToString() == "unitOfWork.SaveChangesAsync");
        var commit = Array.FindIndex(calls, call => call.Expression.ToString() ==
            scope.Declaration.Variables.Single().Identifier.ValueText + ".CommitAsync");
        return Array.IndexOf(calls, acquire) < decision && decision < save && save < commit;
    }
}
