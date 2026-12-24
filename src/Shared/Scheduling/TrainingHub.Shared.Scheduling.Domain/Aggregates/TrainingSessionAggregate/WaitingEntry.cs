using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>A member waiting for all the occurrences of one session, in the order accepted by that session.</summary>
/// <remarks>
/// The request outlives the session: a member who never got a seat is served first in the next session of the
/// training for twelve months (ADR 0213). The same entry then keeps that priority, or the seat it gave.
/// </remarks>
public sealed class WaitingEntry : Entity<WaitingEntryId>
{
    /// <summary>The only account that can claim the offer.</summary>
    public UserId Member { get; private set; }

    /// <summary>The entry's position in the session's sequence, independent of clock precision.</summary>
    public long Position { get; private set; }

    /// <summary>The exclusive deadline, absent while waiting.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    /// <summary>
    /// When the member asked for a seat in the training, which ranks them for its next session, or
    /// <see langword="null"/> for somebody the trainer invited without a request, or who refused a seat in another
    /// session and can still answer for this one (WAI-16).
    /// </summary>
    public DateTimeOffset? RequestedAt { get; private set; }

    /// <summary>
    /// The exclusive end of the priority, or <see langword="null"/> while the session waited for has not begun.
    /// </summary>
    public DateTimeOffset? PriorityEndsAt { get; private set; }

    /// <summary>
    /// Whether this request already gave its member a seat to answer for in another session, or they took one.
    /// They still wait here, and are served first nowhere else.
    /// </summary>
    public bool PrioritySpent { get; private set; }

    /// <summary>
    /// Whether the seat is held before enrollment opens to everybody. Only such an offer carries both a
    /// deadline and the end of the priority it used: a request kept after its session has no deadline.
    /// </summary>
    internal bool IsPriorityOffer => ExpiresAt is not null && PriorityEndsAt is not null;

    private WaitingEntry(WaitingEntryId id, UserId member, long position) : base(id)
    {
        Member = member;
        Position = position;
    }

    internal static WaitingEntry Join(UserId member, long position, DateTimeOffset? requestedAt = null)
        => new(WaitingEntryId.Generate(), member, position) { RequestedAt = requestedAt };

    internal void OfferUntil(DateTimeOffset deadline) => ExpiresAt = deadline;

    /// <summary>Holds a seat before the opening, for a request made in other sessions, which this one takes over.</summary>
    internal void ServeFirst(DateTimeOffset priorityEndsAt, DateTimeOffset deadline)
    {
        PriorityEndsAt = priorityEndsAt;
        ExpiresAt = deadline;
    }

    internal void SpendPriority() => PrioritySpent = true;

    /// <summary>Leaves the seat offered alone: once it is answered or taken back, nothing was asked here.</summary>
    internal void EndRequest() => RequestedAt = null;

    /// <summary>
    /// Records that the member asks again beside the seat they can still answer for. Their request is new: it goes to the
    /// back of the list, and no offer used it up (WAI-16).
    /// </summary>
    /// <param name="request">The new request, with its own place and instant.</param>
    internal void AskAgain(WaitingEntry request)
    {
        Position = request.Position;
        RequestedAt = request.RequestedAt;
        PrioritySpent = false;
    }

    // The first end recorded stands: a session that begins and is canceled later grants no longer priority.
    internal void OutliveTheSession(DateTimeOffset priorityEndsAt)
    {
        PriorityEndsAt ??= priorityEndsAt;
        ExpiresAt = null;
    }
}
