using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Search;

namespace TrainingHub.Shared.Catalog.Infrastructure.Search;

/// <summary>
/// The two orders the search index is read in, each defined once and named for what a caller gets.
/// </summary>
/// <remarks>
/// A closed set a caller chooses from rather than a sort expression it composes: a total order is
/// a correctness property, and ADR 0071 argues each of these two. They sit beside the index they
/// sort, apart from the one order every aggregate shares in
/// <see cref="QueryableOrderingExtensions"/>, because the index is this module's read model and no
/// other module pages it (ADR 0109).
/// </remarks>
public static class SearchIndexOrderingExtensions
{
    /// <summary>
    /// Orders search index entries by title, ties broken by identifier.
    /// </summary>
    /// <remarks>
    /// The second order in this repository, and the exception is argued rather than assumed. The
    /// index is not made of aggregates, and the day a document was written into a read model is a
    /// fact about the read model rather than about the training — a catalog sorted by when the
    /// indexer happened to reach a row would reshuffle itself after every replay. A title is what
    /// a visitor scans, so a title is the default it sorts on; the date its sibling below sorts on
    /// is the <em>training's</em> own first publication, read back from the write model, which no
    /// replay moves (ADR 0071, ADR 0226).
    /// <para>
    /// The tie-break is the same decision <see cref="QueryableOrderingExtensions.NewestFirst{TAggregate,TEntityId}"/> makes and
    /// matters more here: two trainers may legitimately offer the same title — the uniqueness index
    /// is per trainer — so ties are ordinary rather than a clock accident.
    /// </para>
    /// <para>
    /// One definition, for the same reason as the other: both stacks page this index, and two
    /// endpoints ordering differently would page the same data inconsistently (ADR 0001, ADR 0029).
    /// </para>
    /// </remarks>
    /// <param name="source">The query to order, already filtered.</param>
    public static IOrderedQueryable<TrainingSearchEntry> AlphabeticallyByTitle(
        this IQueryable<TrainingSearchEntry> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source
            .OrderBy(entry => entry.Title)
            .ThenBy(entry => entry.TrainingId);
    }

    /// <summary>
    /// Orders search index entries by first publication, the latest first, ties broken by
    /// identifier.
    /// </summary>
    /// <remarks>
    /// The third order, and the argument the class doc demands is ADR 0071's: what a visitor asking
    /// for "newest" is owed is the training's date, not the row's — the entry carries the training's
    /// own <c>FirstPublishedOn</c>, read back from the write model beside the title, so a re-index
    /// rewrites the same instant rather than a new one. It is the day the public could first read
    /// the training and not the day its trainer began writing it, which for a draft may be months
    /// earlier (ADR 0226). A training taken back to a draft and published again keeps that date:
    /// it is back, not new.
    /// <para>
    /// The tie-break is the identifier, as everywhere: two instants collide at the platform's
    /// timer interval, and a tied pair left to the server's whim is a row on two pages or on none
    /// (ADR 0001). Descending on the date, ascending on the tie — the pair the
    /// <c>IX_TrainingSearchEntry_OfferedNewest</c> index stores.
    /// </para>
    /// <para>
    /// An entry with no date was never published, so the visibility filter has already left it out
    /// by the time anything is ordered.
    /// </para>
    /// </remarks>
    /// <param name="source">The query to order, already filtered.</param>
    public static IOrderedQueryable<TrainingSearchEntry> NewestOnOffer(
        this IQueryable<TrainingSearchEntry> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source
            .OrderByDescending(entry => entry.FirstPublishedOnUtc)
            .ThenBy(entry => entry.TrainingId);
    }
}
