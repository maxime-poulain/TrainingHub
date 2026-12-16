using Microsoft.CodeAnalysis;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Common.Results;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What a variable that holds a <see cref="Result"/> is called.
/// </summary>
/// <remarks>
/// A use case keeps what a behavior answered in a local variable and matches on it a line later,
/// and nearly every such variable is a <c>var</c>: the name is the only place a reader learns that
/// it holds a <c>Result</c> rather than a fact. <c>changed</c> reads as something that happened,
/// where the variable may hold a refusal (ADR 0131).
/// </remarks>
public sealed class ResultNamingRules
{
    /// <summary>
    /// Every local holding a result, says Result in its name.
    /// </summary>
    /// <remarks>
    /// The type is asked of the compiler, through <see cref="BoundSources"/>, because nothing else
    /// knows it: a <c>var</c> does not write it, and the text's use of a variable — a <c>Match</c>, a
    /// <c>Bind</c> — is shared with other types. The rule runs one way: a name ending in
    /// <c>Result</c> may hold a <c>PagedResult&lt;T&gt;</c>, and a <c>Task&lt;Result&gt;</c> not yet
    /// awaited is not a result.
    /// <para>
    /// Two guards come before the verdict, because both failures would otherwise pass. The rule
    /// must find results at all, or a compilation that bound nothing would satisfy it. And every
    /// local must have been typed: a local the compiler could not type — a reference missing from
    /// the compilation — is one this rule cannot judge, and it is named rather than skipped.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0131",
        "a local variable whose type is Result or Result<T> is named result, or a name that ends in Result")]
    public void EveryLocalHoldingAResult_SaysResultInItsName()
    {
        var untyped = BoundSources.Locals
            .Where(local => local.Type.TypeKind == TypeKind.Error)
            .Select(local =>
                $"{Where(local)} declares {local.Name}, which the compiler could not type. A local this " +
                "rule cannot type is one it cannot judge: build the solution in the configuration the " +
                "suite runs in, and give the architecture suite a reference to the project that declares it");

        var misnamed = BoundSources.Locals
            .Where(local => HoldsAResult(local.Type))
            .Selected("local variable holding a Result")
            .Where(local => !SaysResult(local.Name))
            .Select(local =>
                $"{Where(local)} names {local.Name} a variable that holds a " +
                $"{local.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)}. Call it result, " +
                "or a name that ends in Result and says what was asked — changeResult, erasureResult — and " +
                "never a participle such as changed, which reads as a fact where the variable may be a " +
                "refusal (ADR 0131)");

        untyped.Concat(misnamed).ShouldHold();
    }

    /// <summary>Whether a type is the kernel's <see cref="Result"/> or a <see cref="Result{TValue}"/>.</summary>
    private static bool HoldsAResult(ITypeSymbol type) =>
        type is INamedTypeSymbol named
        && named.ContainingNamespace.ToDisplayString() == typeof(Result).Namespace
        && named.Name == nameof(Result)
        && named.Arity <= 1;

    /// <summary>Whether a name is <c>result</c>, or ends in <c>Result</c> after a word of its own.</summary>
    private static bool SaysResult(string name) =>
        name == "result"
        || (name.Length > nameof(Result).Length && name.EndsWith(nameof(Result), StringComparison.Ordinal));

    private static string Where(DeclaredLocal local) => $"{SourceTree.Relative(local.Path)}:{local.Line}";
}
