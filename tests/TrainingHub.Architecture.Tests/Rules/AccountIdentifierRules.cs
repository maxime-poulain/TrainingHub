using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// The identifier of an account is the kernel's, because an account belongs to no bounded context.
/// </summary>
/// <remarks>
/// <c>UserId</c> was declared in the Catalog's domain while the Catalog was the only context.
/// Scheduling names the account behind an enrollment, and one bounded context never references
/// another (ADR 0109): left where it was, the type would have been either unreachable or declared
/// twice. ADR 0112 moves it to the kernel, and this is what keeps a second one from appearing.
/// </remarks>
public sealed class AccountIdentifierRules
{
    /// <summary>
    /// The account identifier, is declared in the kernel and nowhere else.
    /// </summary>
    [Fact]
    [ArchitectureRule("0112",
        "the identifier of an account is declared once, in the kernel, and no bounded context declares another")]
    public void TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse()
    {
        string[] names = ["UserId", "AccountId", "MemberId"];

        var misplaced = typeof(UserId).Assembly == Solution.Kernel
            ? Array.Empty<string>()
            :
            [
                $"UserId is declared in {typeof(UserId).Assembly.GetName().Name}. An account belongs to " +
                "no bounded context, so its identifier is the kernel's (ADR 0112)"
            ];

        Solution.Backend
            .Where(assembly => assembly != Solution.Kernel)
            .DeclaredTypes()
            .Selected("type declared outside the kernel")
            .Where(type => names.Contains(type.Name, StringComparer.Ordinal))
            .Select(type =>
                $"{type.FullName} is a second identifier of an account. Every context names an account " +
                "with the kernel's UserId (ADR 0112)")
            .Concat(misplaced)
            .ShouldHold();
    }
}
