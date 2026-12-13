using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// The domain is told what time it is; it never finds out by itself.
/// </summary>
/// <remarks>
/// The Catalog has no rule about time, so the question never came up there. Scheduling is made of
/// them — an occurrence starts in the future, a reschedule owes forty-eight hours of notice — and
/// ADR 0113 settles where the present instant comes from: the application layer reads the clock
/// once and passes the instant in. Read from the source rather than from the compiled types,
/// because a property read inside a method body leaves nothing for reflection to find.
/// </remarks>
public sealed class DomainClockRules
{
    private static readonly string[] Clocks =
    [
        "DateTime.Now", "DateTime.UtcNow", "DateTime.Today",
        "DateTimeOffset.Now", "DateTimeOffset.UtcNow",
        "TimeProvider",
    ];

    /// <summary>
    /// No domain type, reads a clock.
    /// </summary>
    [Fact]
    [ArchitectureRule("0113",
        "a domain behavior whose rule depends on the present instant receives it as a parameter, and no domain type reads a clock")]
    public void NoDomainType_ReadsAClock() =>
        SourceTree.SourceFiles
            .Where(file => SourceTree.Relative(file).StartsWith("src/", StringComparison.Ordinal)
                           && SourceTree.Relative(file).Contains(".Domain/", StringComparison.Ordinal))
            .Selected("source file of a domain project")
            .SelectMany(file => Clocks
                .Where(clock => SourceTree.ReadText(file).Contains(clock, StringComparison.Ordinal))
                .Select(clock =>
                    $"'{SourceTree.Relative(file)}' names {clock}. The domain is handed the present " +
                    "instant as a parameter; reading a clock makes the rule depend on something no " +
                    "signature shows"))
            .ShouldHold();
}
