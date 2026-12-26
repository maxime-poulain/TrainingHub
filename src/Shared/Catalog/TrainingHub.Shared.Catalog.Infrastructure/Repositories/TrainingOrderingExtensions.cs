using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Infrastructure.Pagination;

namespace TrainingHub.Shared.Catalog.Infrastructure.Repositories;

/// <summary>
/// The order a trainer reads their own trainings in, defined once for the repository of the layered
/// stack and the query handler of the CQRS stack (ADR 0226).
/// </summary>
/// <remarks>
/// An order of its own beside
/// <see cref="QueryableOrderingExtensions.NewestFirst{TAggregate,TEntityId}"/>, which answers "what
/// was added lately" and stays the order of the administration's list. A trainer who opens their
/// trainings asks "where was I": they write a draft in several sittings, and the one they left
/// yesterday must not sink under the ones they created since.
/// </remarks>
public static class TrainingOrderingExtensions
{
    /// <summary>
    /// Orders trainings by their last change, the latest first, ties broken by identifier.
    /// </summary>
    /// <remarks>
    /// A training nobody changed since it was created carries no modification, so its creation is
    /// its last change. The identifier settles what remains, for the reason ADR 0001 gives: two
    /// saves within one tick of the clock carry the same instant, and a tied pair left to the
    /// server's whim is a row on two pages or on none.
    /// <para>
    /// No index stores this order, and none is worth its writes: the unique index on the trainer
    /// and the title already narrows the query to the trainings of one person.
    /// </para>
    /// </remarks>
    /// <param name="trainings">The query to order, already filtered.</param>
    /// <returns>The trainings, in a total order a page can be cut from.</returns>
    public static IOrderedQueryable<Training> LastChangedFirst(this IQueryable<Training> trainings)
    {
        ArgumentNullException.ThrowIfNull(trainings);

        return trainings
            .OrderByDescending(training => training.ModifiedOn ?? training.CreatedOn)
            .ThenBy(training => training.Id);
    }
}
