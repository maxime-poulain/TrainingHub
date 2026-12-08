using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Inheritance is a decision, so a class that nobody inherits says so.
/// </summary>
/// <remarks>
/// A class left open is a promise of extensibility nobody made and nobody keeps. It permits an
/// inheritance the type was never designed to survive, and it stops a reader telling a deliberate
/// extension point from a type that simply never got the keyword. The repository applied this
/// unevenly for a long time — sealed on one request contract and not on the one beside it — which is
/// what a convention with nothing holding it always looks like.
/// </remarks>
public sealed class SealingRules
{
    /// <summary>
    /// Every type this suite can see, across every assembly it references.
    /// </summary>
    /// <remarks>
    /// The scope is the whole point, and it is why this rule is written by hand rather than with
    /// NetArchTest's <c>AreNotInheritedByAnyType</c>. That predicate exists in the fork and would be
    /// the natural instrument, but it can only see the types loaded into the scan it runs in: applied
    /// one assembly at a time it would call a domain class uninherited when its only subclass lives
    /// in infrastructure, and demand a <c>sealed</c> that does not compile.
    /// <para>
    /// "Nobody inherits it" is a statement about everything, so it can only be made by something that
    /// sees everything — including the test projects, since a production class whose only subclass is
    /// a test double cannot be sealed either. That is why this project references the whole solution.
    /// </para>
    /// </remarks>
    private static IReadOnlyList<Type> Everything { get; } =
    [
        .. Solution.All.SelectMany(assembly => assembly.DeclaredTypes())
    ];

    private static IReadOnlySet<Type> Inherited { get; } =
        Everything
            .Select(type => type.BaseType)
            .Where(baseType => baseType is not null)
            // A generic base is recorded by its open definition: TestAggregate derives from
            // AggregateRoot<TestAggregateId>, and what that keeps open is AggregateRoot<>.
            .Select(baseType => baseType!.IsGenericType ? baseType.GetGenericTypeDefinition() : baseType)
            .ToHashSet();

    /// <summary>
    /// Every class nobody inherits, is sealed.
    /// </summary>
    [Fact]
    [ArchitectureRule("0014",
        "a class nobody inherits is sealed, so that an open one means somebody meant it")]
    public void EveryClassNobodyInherits_IsSealed() =>
        Everything
            // Abstract covers static too — a static class is abstract and sealed at once — and
            // interfaces, records and value types are not what this rule is about.
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .Selected("concrete class")
            .Where(type => !type.IsSealed && !Inherited.Contains(type))
            .Select(type =>
                $"{type.FullName} is open and nothing derives from it. Either seal it, or the type " +
                "that inherits it is missing")
            .ShouldHold();

    /// <summary>
    /// Every abstract class, is actually inherited.
    /// </summary>
    [Fact]
    [ArchitectureRule("0014",
        "an abstract class exists to be inherited, so one that nobody inherits is dead")]
    public void EveryAbstractClass_IsActuallyInherited() =>
        // Not the converse of the rule above — that would be the same statement twice — but the
        // other half of the same idea. Sealing says "this is not an extension point"; an abstract
        // class says "this is nothing but an extension point", and one nobody extends is a base for
        // a hierarchy that was removed, or never arrived.
        Everything
            .Where(type => type is { IsClass: true, IsAbstract: true, IsSealed: false })
            .Selected("abstract class")
            .Where(type => !Inherited.Contains(type))
            .Select(type =>
                $"{type.FullName} is abstract and nothing derives from it — a base class with no " +
                "hierarchy under it")
            .ShouldHold();

    /// <summary>
    /// Every set the code closes, is declared closed.
    /// </summary>
    /// <remarks>
    /// The third position between sealed and open, which C# 15 gave a keyword. A base whose cases
    /// all live inside it — <c>Result</c>'s private success and failure, the three nested outcomes
    /// of a password reset — or whose constructors nobody outside can call is a closed set in
    /// everything but name. Before <c>closed</c> it said so with a private constructor, or did not
    /// say so at all and let any assembly derive a case the matchers were never written for.
    /// Declared, the compiler keeps every subtype in the base's assembly and holds every switch
    /// over it to naming each case (ADR 0101).
    /// <para>
    /// Read through the attribute the compiler emits for the keyword, because metadata has no flag
    /// for it: a closed type is an abstract class carrying <c>IsClosedTypeAttribute</c>.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0101",
        "a set whose every case the code already knows is declared closed, so the compiler rather " +
        "than a private constructor keeps it shut")]
    public void EverySetTheCodeCloses_IsDeclaredClosed() =>
        Everything
            .Where(type => type is { IsClass: true, IsAbstract: true, IsSealed: false })
            .Where(IsClosedByHand)
            .Selected("abstract class whose cases the code already closes")
            .Where(type => !IsDeclaredClosed(type))
            .Select(type =>
                $"{type.FullName} is a closed set — every case is declared inside it, or no one " +
                "outside can call its constructor — and does not say so. Declare it `closed`, and " +
                "drop the private constructor that kept it shut by hand")
            .ShouldHold();

    /// <summary>
    /// Whether a type is shut by its own shape: every subtype nested inside it, or every
    /// constructor private.
    /// </summary>
    private static bool IsClosedByHand(Type type)
    {
        var cases = Everything
            .Where(candidate => candidate.BaseType is { } baseType
                                && (baseType.IsGenericType ? baseType.GetGenericTypeDefinition() : baseType) == type)
            .ToArray();

        var constructors = type.GetConstructors(
            System.Reflection.BindingFlags.Instance
            | System.Reflection.BindingFlags.Public
            | System.Reflection.BindingFlags.NonPublic);

        return cases.Length > 0
               && (cases.All(subtype => subtype.DeclaringType == type)
                   || constructors.All(constructor => constructor.IsPrivate));
    }

    /// <summary>
    /// Whether a type carries the attribute the compiler emits for the <c>closed</c> keyword.
    /// </summary>
    private static bool IsDeclaredClosed(Type type) =>
        type.CustomAttributes.Any(attribute =>
            attribute.AttributeType.FullName == "System.Runtime.CompilerServices.IsClosedTypeAttribute");
}
