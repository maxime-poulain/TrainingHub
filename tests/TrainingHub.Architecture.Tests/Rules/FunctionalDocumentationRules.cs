using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Architecture.Tests.Traceability;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Evidence cited by functional pages, rules, contracts, architecture and acceptance criteria.
/// </summary>
/// <remarks>
/// A business rule there carries the records that decided it and the tests that prove it (ADR 0134).
/// A citation is a promise a reader acts on: they open the record, or run the test, to learn what
/// the rule really means. Renaming a test, or deleting it, used to leave the citation pointing at
/// nothing, and nothing said so. These rules read the tables the way a reader does, and fail where
/// the promise no longer holds.
/// </remarks>
public sealed partial class FunctionalDocumentationRules
{
    private static readonly string Functional = Path.Combine(SourceTree.RepositoryRoot, "docs", "functional");
    private static readonly string Guides = Path.Combine(SourceTree.RepositoryRoot, "docs");

    /// <summary>
    /// Every test the functional rules cite, exists.
    /// </summary>
    /// <remarks>
    /// The column headed <c>Tests</c> holds citations and nothing else: <c>ClassName.MethodName</c>
    /// in backticks, or a dash. Anything else in it is reported too, because a citation the rule
    /// cannot read is one it cannot check. A test is a method carrying <c>[Fact]</c> or
    /// <c>[Theory]</c>, declared by the class the citation names, anywhere under <c>tests/</c>.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0134",
        "every test the functional rules cite is a test this repository runs")]
    public void EveryTestTheFunctionalRulesCite_Exists()
    {
        var tests = DeclaredTests();

        TestCells()
            .Selected("cell of a Tests column")
            .SelectMany(cell => Citations(cell.Text) is { } citations
                ? citations
                    .Where(citation => !tests.Contains(citation))
                    .Select(citation =>
                        $"{cell.Where} cites `{citation}`, and no class under tests/ declares a test of that name")
                : [$"{cell.Where} holds '{cell.Text}', which is neither a dash nor a list of `ClassName.MethodName`"])
            .ShouldHold();
    }

    /// <summary>
    /// Every record the functional rules cite, exists.
    /// </summary>
    [Fact]
    [ArchitectureRule("0134",
        "every record they cite is a record it holds")]
    public void EveryRecordTheFunctionalRulesCite_Exists() =>
        Documents()
            .SelectMany(path => SourceTree.ReadLines(path)
                .SelectMany((line, index) => RecordCitation().Matches(line)
                    .Select(match => (Where: $"{SourceTree.Relative(path)}:{index + 1}", Number: match.Groups[1].Value))))
            .Selected("record citation")
            .Where(citation => AdrCatalog.Find(citation.Number) is null)
            .Select(citation => $"{citation.Where} cites ADR {citation.Number}, which docs/adr/ does not hold")
            .ShouldHold();

    private static IEnumerable<string> Documents() =>
        Directory.EnumerateFiles(Functional, "*.md", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Guides, "05-business-rules.md", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Guides, "11-integration-contracts.md", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Guides, "12-technical-architecture.md", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Guides, "13-acceptance-criteria.md", SearchOption.AllDirectories))
            .Concat(TopicPages("business-rules"))
            .Concat(TopicPages("acceptance-criteria"))
            .Order(StringComparer.Ordinal);

    private static IEnumerable<string> TopicPages(string chapter) =>
        Directory.EnumerateDirectories(Guides)
            .Select(context => Path.Combine(context, chapter))
            .Where(Directory.Exists)
            .SelectMany(directory => Directory.EnumerateFiles(directory, "*.md", SearchOption.AllDirectories));

    /// <summary>Every cell under a column headed <c>Tests</c>, with the line it sits on.</summary>
    private static IEnumerable<(string Where, string Text)> TestCells()
    {
        foreach (var path in Documents())
        {
            var lines = SourceTree.ReadLines(path);
            var column = -1;

            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index].Trim();

                if (!line.StartsWith("|", StringComparison.Ordinal))
                {
                    column = -1;
                    continue;
                }

                var cells = Cells(line);

                if (column < 0)
                {
                    column = Array.FindIndex(cells, cell => cell == "Tests");
                }
                else if (!cells.All(cell => cell.Trim(':').All(character => character == '-')))
                {
                    yield return ($"{SourceTree.Relative(path)}:{index + 1}", cells[column]);
                }
            }
        }
    }

    private static string[] Cells(string row) =>
        [.. row.Trim('|').Split('|').Select(cell => cell.Trim())];

    /// <summary>The citations a cell holds, an empty list for a dash, or null when it holds anything else.</summary>
    private static IReadOnlyList<string>? Citations(string cell)
    {
        if (cell == "—")
        {
            return [];
        }

        var parts = cell.Split(',', StringSplitOptions.TrimEntries);
        var citations = parts.Select(part => TestCitation().Match(part)).ToArray();

        return citations.All(match => match.Success)
            ? [.. citations.Select(match => match.Groups[1].Value)]
            : null;
    }

    /// <summary>Every <c>ClassName.MethodName</c> under <c>tests/</c> whose method is a fact or a theory.</summary>
    private static HashSet<string> DeclaredTests() =>
    [
        .. SourceTree.SourceFiles
            .Where(path => SourceTree.Relative(path).StartsWith("tests/", StringComparison.Ordinal))
            .SelectMany(path => CSharpSyntaxTree.ParseText(SourceTree.ReadText(path)).GetRoot()
                .DescendantNodes()
                .OfType<MethodDeclarationSyntax>()
                .Where(IsATest)
                .Select(method => $"{((TypeDeclarationSyntax)method.Parent!).Identifier.Text}.{method.Identifier.Text}"))
    ];

    private static bool IsATest(MethodDeclarationSyntax method) =>
        method.Parent is TypeDeclarationSyntax
        && method.AttributeLists
            .SelectMany(list => list.Attributes)
            .Any(attribute => attribute.Name.ToString() is "Fact" or "Theory");

    [GeneratedRegex(@"^`([A-Z][A-Za-z0-9_]*\.[A-Z][A-Za-z0-9_]*)`$")]
    private static partial Regex TestCitation();

    [GeneratedRegex(@"\bADR (\d{4})\b")]
    private static partial Regex RecordCitation();
}
