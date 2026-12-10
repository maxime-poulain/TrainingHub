using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Domain.TrainingCatalog.Trainings.ValueObjects;
using TrainingHub.TrainingCatalog.Infrastructure.Search;
using TrainingHub.TrainingCatalog.Infrastructure.ThirdParty.EfCore.Search;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What the Search Indexing context keeps to itself, now that it has something to keep (ADR 0059).
/// </summary>
/// <remarks>
/// The context was a port with a fake behind it for as long as these decisions cost nothing. A read
/// model with two tables and a query surface can be taken apart in two ways that both look like
/// ordinary shortcuts — a second writer, and a reader that gives up and asks the write model — so
/// both are refused here rather than left to a reviewer.
/// </remarks>
public sealed class SearchIndexRules
{
    /// <summary>
    /// The tables the index is made of. Nothing outside its own layer knows they exist.
    /// </summary>
    private static readonly string[] IndexTables =
    [
        "TrainingSearchEntry",
        "TrainingSearchTerm",
        "TrainingSearchTopic"
    ];

    /// <summary>
    /// The layer allowed to name them: the one holding the adapter, its configuration and the
    /// migration that created them.
    /// </summary>
    private static readonly string TheIndexsOwnLayer = Layout.SourceRoot(typeof(TrainingSearchIndexer).Assembly);

    /// <summary>
    /// No layer above the index, names the tables it is made of.
    /// </summary>
    /// <remarks>
    /// The published language of this context is two ports — one that writes and one that reads —
    /// and its storage is nobody else's business. The temptation is specific rather than abstract:
    /// every query handler on the CQRS host projects columns out of a <c>DbSet</c>, so the obvious
    /// way to write the catalog's reader was to open one over the index. It would have worked,
    /// and it would have made a bounded context into a table this application happens to share.
    /// <para>
    /// Read off the source, because the claim is about what a file <em>says</em>: a handler naming
    /// the entity in a generic argument leaves it in the metadata, and one naming it in a raw SQL
    /// string does not.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0059",
        "the index's storage belongs to the index: everything else reaches it through the two " +
        "ports, or not at all")]
    public void NoLayerAboveTheIndex_NamesTheTablesItIsMadeOf() =>
        SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(file => file.StartsWith("src/", StringComparison.Ordinal))
            .Where(file => !file.StartsWith(TheIndexsOwnLayer, StringComparison.Ordinal))
            .Selected("source file outside the index's own layer")
            .SelectMany(file => IndexTables
                .Where(table => Text(file).Contains(table, StringComparison.Ordinal))
                .Select(table =>
                    $"'{file}' names '{table}'. The search index's storage is the Search Indexing " +
                    "context's own: what reads it is ITrainingSearchQuery and what writes it is " +
                    "ITrainingSearchIndexer, and a second door makes the two one context (ADR 0059)"))
            .ShouldHold();

    /// <summary>
    /// The two aggregate collections. Naming one is how a reader gives up on the index.
    /// </summary>
    private static readonly string[] TheWriteModel =
    [
        ".Trainings",
        ".Trainers",
        "Repository"
    ];

    /// <summary>
    /// No catalog search, reads the write model.
    /// </summary>
    /// <remarks>
    /// The point of having built an index. ADR 0055 refused this context a query surface until there
    /// was an index behind it, on the grounds that a facade over the same tables would be "building
    /// the second system to avoid a <c>LIKE</c>" — and a search path that quietly reached back into
    /// the trainings table would be exactly that, with the index left as decoration.
    /// <para>
    /// The set is found by what a file does rather than by a list of paths: asking the index its
    /// question means naming the port and calling it, so the rule covers the file that will be added
    /// tomorrow. The indexer is not among them and must not be — it reads the write model on
    /// purpose, once per fact, which is what a projection is.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0059",
        "a search that falls back on the aggregates has not been built; the index is the answer or " +
        "there is no index")]
    public void NoCatalogSearch_ReadsTheWriteModel() =>
        SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(file => file.StartsWith("src/", StringComparison.Ordinal))
            .Where(file => Text(file).Contains("ITrainingSearchQuery", StringComparison.Ordinal)
                           && Text(file).Contains("SearchAsync(", StringComparison.Ordinal))
            .Selected("file asking the search index its question")
            .SelectMany(file => TheWriteModel
                .Where(term => Text(file).Contains(term, StringComparison.Ordinal))
                .Select(term =>
                    $"'{file}' names '{term}'. A catalog search reads the index and nothing else: " +
                    "reaching the aggregates from here restores the scan ADR 0055 recorded and " +
                    "leaves the index as decoration (ADR 0059)"))
            .ShouldHold();

    /// <summary>
    /// Every topic the domain declares, fits the index column.
    /// </summary>
    /// <remarks>
    /// The green failure this one refuses: a new <c>Topic</c> wider than the column would fail on
    /// the first training filed under it, at index time inside a consumer — no build breaks, and
    /// no suite that does not create precisely that training goes red. The bound is read off the
    /// configuration rather than restated, so narrowing the column without consulting the domain
    /// turns this red the same way widening a name does (ADR 0069).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0069",
        "the index stores a topic by the name the domain spells, and every name the domain declares fits")]
    public void EveryTopicTheDomainDeclares_FitsTheIndexColumn()
    {
        var bound = TopicColumnBound();

        Topic.GetTopics()
            .Selected("topic the domain declares")
            .Where(topic => topic.Name.Length > bound)
            .Select(topic =>
                $"'{topic.Name}' is {topic.Name.Length} characters and the index column holds " +
                $"{bound}. The first training filed under it would fail at index time, in a " +
                "consumer, long after every build was green (ADR 0069)")
            .ShouldHold();
    }

    /// <summary>
    /// The catalog's reader, and the two names its orders answer to.
    /// </summary>
    private static readonly string TheCatalogsReader = Layout.FileOf(typeof(TrainingSearchQuery));

    /// <summary>
    /// The catalog, orders only by its named orders.
    /// </summary>
    /// <remarks>
    /// The two orders are the published set (ADR 0071): each is a named extension defined once in
    /// <c>QueryableOrderingExtensions</c>, total by construction, and the reader chooses one. What
    /// this refuses is the quiet third — an <c>OrderBy</c> written inline over the entries, which
    /// would be an order nobody named, nobody published, and nobody made total. The facets' own
    /// <c>OrderBy(facet ...)</c> stays out of reach on purpose: alphabetical facets are that
    /// question's whole answer, not a page walk.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0071",
        "the catalog's orders are a closed set of named total orders a caller chooses from, " +
        "never a sort expression composed in place")]
    public void TheCatalog_OrdersOnlyByItsNamedOrders()
    {
        var reader = Text(TheCatalogsReader);

        new[] { "AlphabeticallyByTitle", "NewestOnOffer" }
            .Selected("order the catalog publishes")
            .Where(order => !reader.Contains(order + "()", StringComparison.Ordinal))
            .Select(order =>
                $"'{TheCatalogsReader}' no longer calls '{order}()'. The two published orders " +
                "are the closed set a caller chooses from, and each exists exactly once, in " +
                "QueryableOrderingExtensions (ADR 0071)")
            .ShouldHold();

        new[] { "OrderBy(entry", "OrderByDescending(entry" }
            .Selected("shape of an inline order over the entries")
            .Where(shape => reader.Contains(shape, StringComparison.Ordinal))
            .Select(shape =>
                $"'{TheCatalogsReader}' contains '{shape}'. An order written in place is one " +
                "nobody named, nobody published and nobody made total: the reader chooses among " +
                "the named extensions, or the order does not exist (ADR 0071)")
            .ShouldHold();
    }

    /// <summary>
    /// What narrowing the page and the facets are obliged to share, and how many times each may be
    /// written for that to still be one narrowing.
    /// </summary>
    /// <remarks>
    /// Two counts are exact and one is a floor, and the difference says what each is guarding. The
    /// visibility predicate and the term's <c>LIKE</c> exist once because a second copy is a second
    /// question — the moment one drifts, a facet advertises a shelf the search answers nothing on.
    /// The call is a floor because a third read of the offered entries would be welcome, so long as
    /// it goes through the same door.
    /// </remarks>
    private static readonly (string Shape, int Times, bool Exactly, string Why)[] TheSharedNarrowing =
    [
        ("entry.IsPublished", 1, true,
         "what 'on offer' means is composed once and read by both, so a facet cannot be counted " +
         "over a population the search would not answer"),
        ("EF.Functions.Like", 1, true,
         "the term is matched in one place; a second copy is a second reading of the same words, " +
         "and the numbers beside the chips would start describing a different search"),
        ("OfferedMatching(term)", 2, false,
         "both reads go through the shared narrowing — the page and the facets, and anything " +
         "asking the same question later")
    ];

    /// <summary>
    /// The catalog's facets, are counted under the same question the search answers.
    /// </summary>
    /// <remarks>
    /// ADR 0069 counted the facets over the whole catalog and said so; ADR 0080 reversed it, and
    /// the reversal only holds if the two reads narrow identically. The failure it refuses is the
    /// quiet one: nothing breaks when the facets keep a copy of the predicate and the search
    /// changes: every suite stays green, and a visitor is shown a chip reading twelve that answers
    /// an empty page. Read off the source, because the claim is about what the file <em>says</em> —
    /// the duplication would compile, and a signature check would see two methods that still take a
    /// term.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0080",
        "a facet is counted under the same question the search answers: both reads narrow through " +
        "one method, so a chip can never advertise a shelf the search would empty")]
    public void TheCatalogsFacets_AreCountedUnderTheSameQuestionTheSearchAnswers()
    {
        var reader = Text(TheCatalogsReader);

        TheSharedNarrowing
            .Selected("shape the page and the facets share")
            .Where(shared => shared.Exactly
                ? Occurrences(reader, shared.Shape) != shared.Times
                : Occurrences(reader, shared.Shape) < shared.Times)
            .Select(shared =>
                $"'{TheCatalogsReader}' writes '{shared.Shape}' " +
                $"{Occurrences(reader, shared.Shape)} times, and it must be " +
                $"{(shared.Exactly ? "exactly" : "at least")} {shared.Times}: " +
                $"{shared.Why} (ADR 0080)")
            .ShouldHold();
    }

    /// <summary>How many times a shape appears in a text, counted ordinally.</summary>
    private static int Occurrences(string text, string shape)
    {
        var count = 0;

        for (var at = text.IndexOf(shape, StringComparison.Ordinal);
             at >= 0;
             at = text.IndexOf(shape, at + shape.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>
    /// The width the topics' configuration declares, read rather than restated.
    /// </summary>
    private static int TopicColumnBound()
    {
        var configuration = Text(Layout.FileOf(typeof(TrainingSearchTopicConfiguration)));

        const string Marker = ".HasMaxLength(";
        var start = configuration.IndexOf(Marker, StringComparison.Ordinal);

        if (start < 0)
        {
            // Vacuity: a configuration that stopped declaring a bound would leave nvarchar(max)
            // behind — every name would fit, and this rule would be asserting nothing at all.
            throw new InvalidOperationException(
                "TrainingSearchTopicConfiguration.cs declares no HasMaxLength. The rule measures " +
                "the domain's names against that bound; with none declared, it asserts nothing.");
        }

        var value = configuration[(start + Marker.Length)..];

        return int.Parse(value[..value.IndexOf(')', StringComparison.Ordinal)],
            System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The text of a repository-relative file.</summary>
    private static string Text(string relativePath) =>
        SourceTree.ReadText(Path.Combine(
            SourceTree.RepositoryRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
}
