using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// What <c>Update</c> means for an aggregate of this context.
/// </summary>
internal static class AggregateRootTrackingExtensions
{
    /// <summary>
    /// Marks the root's own row as modified, and leaves the rest of the aggregate to the tracker.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the root, always.</b> The aggregate is the unit of concurrency and its version is a
    /// column of the root's row. A change that only touched an occurrence would write the
    /// occurrence's row and never the session's, so two such changes made at once would both
    /// pass. Marking the root modified guarantees an UPDATE of its row, and therefore a check of
    /// its version, whatever part of the aggregate the use case changed.
    /// </para>
    /// <para>
    /// <b>Why the root, only.</b> <c>DbSet.Update</c> would walk the whole graph and mark all of it
    /// modified, an occurrence added a moment ago included: it would be written as an UPDATE of a
    /// row that does not exist. Left alone, the tracker tells the three cases apart on its own
    /// when the unit of work commits — an occurrence it has never seen is inserted, one that left
    /// the collection is deleted, one whose schedule moved is updated.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The aggregate was not read or added through this session, so there is nothing to compare it
    /// against.
    /// </exception>
    public static void MarkRootAsChanged(this SchedulingDbContext context, IAggregateRoot aggregate)
    {
        var entry = context.Entry(aggregate);

        if (entry.State == EntityState.Detached)
        {
            throw new InvalidOperationException(
                $"This {aggregate.GetType().Name} is not tracked by the unit of work: it was neither read nor "
                + "added through its repository in this scope, so its changes cannot be told from its state.");
        }

        if (entry.State == EntityState.Unchanged)
        {
            entry.State = EntityState.Modified;
        }
    }
}
