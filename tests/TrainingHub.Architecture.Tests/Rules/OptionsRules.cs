using System.Text.RegularExpressions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Infrastructure.Email;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What a configuration knob owes the host that binds it.
/// </summary>
/// <remarks>
/// Three options classes learned this one at a time — storage, mail, logging — and the outbox
/// was the fourth, bound with no validation at all until ADR 0033. The rule generalizes what the
/// precedents already agreed on, so the fifth section starts validated instead of rediscovering
/// the lesson. Measured, not assumed: written against the unvalidated outbox binding, and it
/// failed naming that line before the binding was converted.
/// </remarks>
public sealed partial class OptionsRules
{
    /// <summary>
    /// A binding site: <c>Configure&lt;TOptions&gt;</c> or <c>AddOptions&lt;TOptions&gt;</c>.
    /// </summary>
    /// <remarks>
    /// Only statements that read a configuration section count as bindings — a
    /// <c>Configure&lt;TOptions&gt;</c> handing defaults to a lambda binds nothing and owes no
    /// validation, which is why the population is filtered on <c>GetSection</c> further down.
    /// </remarks>
    [GeneratedRegex(@"(?<method>\.Configure|AddOptions)<(?<options>\w+Options)>")]
    private static partial Regex BindingSite { get; }

    /// <summary>
    /// Every bound options, is validated at startup.
    /// </summary>
    [Fact]
    [ArchitectureRule("0033",
        "a knob that binds from configuration is validated at start-up, so a wrong value refuses " +
        "the host rather than surfacing as the worker's first failure")]
    public void EveryBoundOptions_IsValidatedAtStartup()
    {
        var sites = SourceTree.SourceFiles
            .Where(path => SourceTree.Relative(path).StartsWith("src/", StringComparison.Ordinal))
            .Where(path => !SourceTree.IsGenerated(path))
            .SelectMany(Bindings)
            .Where(site => site.Statement.Contains("GetSection(", StringComparison.Ordinal))
            .ToArray();

        sites
            .Selected("options binding site")
            .Where(site => !site.Statement.Contains(".ValidateOnStart()", StringComparison.Ordinal))
            .Select(site => site.Method == ".Configure"
                ? $"'{site.Path}' binds {site.Options} through Configure<>, which cannot validate " +
                  "at start-up. Bind through AddOptions<>().Bind(...).Validate(...).ValidateOnStart()"
                : $"'{site.Path}' binds {site.Options} without reaching ValidateOnStart(), so a " +
                  "wrong value waits for its first reader instead of refusing the host")
            .ShouldHold();
    }

    /// <summary>
    /// The binding statements of one file: each match with the text up to its terminating
    /// semicolon, which is as far as a fluent options chain can reach.
    /// </summary>
    private static IEnumerable<(string Path, string Method, string Options, string Statement)> Bindings(string path)
    {
        var text = SourceTree.ReadText(path);

        foreach (Match match in BindingSite.Matches(text))
        {
            var end = text.IndexOf(';', match.Index, StringComparison.Ordinal);
            var statement = end < 0 ? text[match.Index..] : text[match.Index..end];

            yield return (
                SourceTree.Relative(path),
                match.Groups["method"].Value,
                match.Groups["options"].Value,
                statement);
        }
    }

    /// <summary>
    /// Only the public site, names the origin emailed links are built on.
    /// </summary>
    /// <remarks>
    /// The reset link, the verification link and a notice's link to a training are pages of one
    /// site. Two settings held its address once, and a third was about to: an options class that
    /// declares a base address of its own is the way a deployment ends up mailing links into two
    /// different places (ADR 0137).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0137",
        "one address, PublicSite:BaseAddress, is the origin of every link an email carries")]
    public void OnlyThePublicSite_NamesTheOriginOfEmailedLinks() =>
        new[] { Solution.SharedInfrastructure, Solution.CatalogInfrastructure, Solution.SchedulingInfrastructure }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type.Name.EndsWith("Options", StringComparison.Ordinal))
            .Selected("options class")
            .Where(type => type != typeof(PublicSiteOptions))
            .SelectMany(type => type.GetProperties()
                .Where(property => property.Name.Contains("BaseAddress", StringComparison.Ordinal))
                .Select(property =>
                    $"{type.Name}.{property.Name} names an origin for links of its own; every emailed link is " +
                    $"built on {PublicSiteOptions.SectionName}:{nameof(PublicSiteOptions.BaseAddress)} (ADR 0137)"))
            .ShouldHold();
}
