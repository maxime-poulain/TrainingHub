using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>A member waiting for all the occurrences of one session, in the order accepted by that session.</summary>
public sealed class WaitingEntry : Entity<WaitingEntryId>
{
    /// <summary>The only account that can claim the offer.</summary>
    public UserId Member { get; private set; }

    /// <summary>The entry's position in the session's sequence, independent of clock precision.</summary>
    public long Position { get; private set; }

    /// <summary>The exclusive deadline, absent while waiting.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    private WaitingEntry(WaitingEntryId id, UserId member, long position) : base(id)
    {
        Member = member;
        Position = position;
    }

    internal static WaitingEntry Join(UserId member, long position) => new(WaitingEntryId.Generate(), member, position);

    internal void OfferUntil(DateTimeOffset deadline) => ExpiresAt = deadline;
}
