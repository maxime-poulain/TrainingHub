using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// How the change tracker compares a list of value objects stored as one document.
/// </summary>
/// <remarks>
/// A converted column is compared whole, and by default by reference: the aggregate keeps one list
/// for its whole life and changes what is in it, so without this the tracker would never see an
/// added or removed value. The comparison is the values' own equality, element by element, and
/// the snapshot is a copy of the list — its elements are immutable and need none.
/// </remarks>
internal static class ValueList
{
    /// <summary>
    /// Builds the comparer for a list of <typeparamref name="TValue"/>.
    /// </summary>
    public static ValueComparer<List<TValue>> Comparer<TValue>()
        where TValue : notnull
        => new(
            (left, right) => left!.SequenceEqual(right!),
            list => list.Aggregate(0, (hash, value) => HashCode.Combine(hash, value.GetHashCode())),
            list => list.ToList());

    /// <summary>
    /// Builds the comparer for the read-only view of a list of <typeparamref name="TValue"/>, when
    /// the view is what the model maps.
    /// </summary>
    public static ValueComparer<IReadOnlyCollection<TValue>> ViewComparer<TValue>()
        where TValue : notnull
        => new(
            (left, right) => left!.SequenceEqual(right!),
            view => view.Aggregate(0, (hash, value) => HashCode.Combine(hash, value.GetHashCode())),
            view => view.ToList());
}
