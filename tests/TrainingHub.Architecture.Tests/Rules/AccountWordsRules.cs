using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Api.Extensions;
using TrainingHub.Shared.Api.Identity;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// The words an account is told: in which language, and from which family (ADR 0158).
/// </summary>
public sealed partial class AccountWordsRules
{
    private const string Decision =
        "an account is written to in the language it recorded and in words that fit what it was, " +
        "and the API's account sentences are read from the translations like the domain's";

    /// <summary>
    /// No application layer, reads the culture of the request.
    /// </summary>
    /// <remarks>
    /// A fact is staged by the application layer and read by a consumer long after the request is
    /// gone, so the language it carries is the account's recorded one, read through
    /// <c>IAccountLanguageQuery</c>. The welcome was the one exception, read from the culture of the
    /// request that made the trainer; ADR 0158 removed it, and this rule keeps it removed.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0158", Decision)]
    public void NoApplicationLayer_ReadsTheCultureOfTheRequest() =>
        new[] { "get_CurrentUICulture", "get_CurrentCulture" }
            .SelectMany(getter => CompiledCalls.To(
                [.. Solution.Applications, .. Solution.LayeredApplications, .. Solution.CqrsApplications],
                nameof(CultureInfo),
                getter))
            .Select(caller =>
                $"{caller.Owner}.{caller.Name} reads the culture of the request. A notice is written " +
                "in the language its recipient recorded, read through IAccountLanguageQuery, never in " +
                "the language of whoever happened to cause it (ADR 0158)")
            .ShouldHold();

    /// <summary>
    /// Every sentence of the account doors, is read from the account family.
    /// </summary>
    /// <remarks>
    /// Three halves. Identity's refusals are described by <see cref="LocalizedIdentityErrorDescriber"/>,
    /// which the API registers. The account controller writes no English sentence of its own into a
    /// problem. And the family and its readers agree in both directions: every key asked exists,
    /// and every key exists because something asks it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0158", Decision)]
    public void EveryAccountSentence_IsReadFromTheAccountFamily()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiIdentity(new ConfigurationBuilder().Build());

        var describer = services.LastOrDefault(service => service.ServiceType == typeof(IdentityErrorDescriber));
        var controller = SourceTree.ReadText(SourceTree.SourceFiles.Single(path =>
            path.EndsWith(Path.DirectorySeparatorChar + "AuthControllerBase.cs", StringComparison.Ordinal)));

        var asked = AskedKey().Matches(controller)
            .Select(match => match.Groups["key"].Value)
            .Concat(typeof(LocalizedIdentityErrorDescriber)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(method => method.Name))
            .ToHashSet(StringComparer.Ordinal);

        var keys = XDocument.Parse(SourceTree.ReadText(Path.Combine(
                SourceTree.RepositoryRoot, "src", "TrainingHub.Translations", "AccountResources.resx")))
            .Root!
            .Elements("data")
            .Select(data => (string?)data.Attribute("name"))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        asked.Should().NotBeEmpty("a rule that finds no sentence asked checks nothing");

        (describer?.ImplementationType == typeof(LocalizedIdentityErrorDescriber)
                ? []
                : new[]
                {
                    "AddApiIdentity registers no LocalizedIdentityErrorDescriber: Identity's refusals " +
                    "would answer in English whatever the caller reads (ADR 0158)"
                })
            .Concat(EnglishSentence().Matches(controller).Select(match =>
                $"AuthControllerBase writes {match.Value.Trim()} itself: an account sentence is read " +
                "from AccountResources, so that it answers in the caller's language (ADR 0158)"))
            .Concat(asked.Except(keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(key =>
                $"'{key}' is asked of the account family, which declares no such key (ADR 0158)"))
            .Concat(keys.Except(asked, StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(key =>
                $"AccountResources.resx declares '{key}', which nothing asks for (ADR 0158)"))
            .ShouldHold();
    }

    [GeneratedRegex(@"\bwords\[""(?<key>\w+)""")]
    private static partial Regex AskedKey();

    // A literal sentence where a problem's text goes: a field's messages or a detail.
    [GeneratedRegex(@"(\[\s*""[A-Z][^""]*\.""\s*\]|Detail\s*=\s*""[^""]*"")")]
    private static partial Regex EnglishSentence();
}
