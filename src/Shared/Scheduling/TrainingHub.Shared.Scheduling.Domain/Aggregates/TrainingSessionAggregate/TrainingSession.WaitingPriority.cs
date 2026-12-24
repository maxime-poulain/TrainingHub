using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

// The members who never got a seat in the training are served before enrollment opens to everybody
// (WAI-12 to WAI-14, ADR 0213). This session holds the seats it gives and the requests made to it. Who is
// next, across the sessions of the training, is decided by EnrollmentDomainService.
public sealed partial class TrainingSession
{
    /// <summary>How long before enrollment opens to everybody the waiting members are served (WAI-12).</summary>
    public static readonly TimeSpan PriorityLeadTime = TimeSpan.FromDays(10);

    /// <summary>How long the first members served have to answer, unless the opening comes first (WAI-13).</summary>
    public static readonly TimeSpan FirstPriorityOfferDuration = TimeSpan.FromDays(7);

    /// <summary>
    /// The least time a member has to answer before the opening. Below it nobody is offered a seat, and everybody
    /// keeps their requests (WAI-12).
    /// </summary>
    public static readonly TimeSpan MinimumPriorityOfferDuration = TimeSpan.FromHours(24);

    /// <summary>How many months a request keeps its priority after the start of the session it was made to (WAI-14).</summary>
    public const int PriorityMonths = 12;

    /// <summary>
    /// When the waiting members were first offered seats here, or <see langword="null"/> while none was. Seats
    /// offered at that instant are held for <see cref="FirstPriorityOfferDuration"/>, and later ones until the opening.
    /// </summary>
    public DateTimeOffset? PriorityServedAt { get; private set; }

    /// <summary>
    /// The exclusive end of the priority given by a request made to this session: twelve months from its first
    /// occurrence, in UTC. A class that awaits a new date counts by its former slot only when no other class has a date.
    /// </summary>
    /// <remarks>
    /// A property computed from the occurrences and mapped to no column. The end is recorded on each request once
    /// the session begins or is called off, and stands from then on.
    /// </remarks>
    public DateTimeOffset? WaitingPriorityEndsAt
        => (_occurrences.Where(occurrence => !occurrence.AwaitsNewDate).Min(occurrence => (DateTimeOffset?)occurrence.FirstStart)
            ?? _occurrences.Min(occurrence => (DateTimeOffset?)occurrence.FirstStart))
            ?.ToUniversalTime().AddMonths(PriorityMonths);

    /// <summary>
    /// The onsite seats still to be offered before the opening: none outside those ten days, nor once less than
    /// <see cref="MinimumPriorityOfferDuration"/> is left to answer.
    /// </summary>
    internal int PrioritySeatsLeft(DateTimeOffset now)
        => Status == TrainingSessionStatus.Published && !KeptForItsParticipants
           && EnrollmentPeriod is { } period && now >= period.OpensAt - PriorityLeadTime
           && period.OpensAt - now >= MinimumPriorityOfferDuration
           && Delivery?.Offers(DeliveryChoice.Onsite) == true
            ? Math.Max(0, FreePlaces - ReservedOnsite(now))
            : 0;

    /// <summary>The requests made here whose member may still be served first in another session.</summary>
    internal IEnumerable<(UserId Member, DateTimeOffset RequestedAt, long Position, DateTimeOffset EndsAt)> PriorityRequests(DateTimeOffset now)
        => _waitingEntries
            .Where(entry => KeepsItsRequest(entry, now))
            .Select(entry => (entry.Member, entry.RequestedAt!.Value, entry.Position, EndOf(entry)!.Value));

    /// <summary>Whether a seat is held here for this member now, whichever way it was offered.</summary>
    internal bool HoldsASeatFor(UserId member, DateTimeOffset now)
        => _waitingEntries.Exists(entry => entry.Member == member && entry.ExpiresAt > now);

    /// <summary>Holds one onsite seat, before the opening, for a member who waited for another session.</summary>
    /// <remarks>Reached through <c>EnrollmentDomainService.OfferPrioritySeatsAsync</c>, which chooses the member.</remarks>
    /// <param name="member">The member served.</param>
    /// <param name="requestedAt">Their oldest request, whose rank comes back if this session is canceled.</param>
    /// <param name="priorityEndsAt">The latest end among the requests this offer uses up.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal: no seat is left to offer, or the member already waits here.</returns>
    internal Result OfferPrioritySeat(UserId member, DateTimeOffset requestedAt, DateTimeOffset priorityEndsAt, DateTimeOffset now)
    {
        EndUnansweredOffers(now);
        if (PrioritySeatsLeft(now) == 0)
        {
            return Result.Failure(TrainingSessionErrorCodes.SeatsExhausted, "There is no seat left to offer before enrollment opens.");
        }

        if (_waitingEntries.Exists(entry => entry.Member == member))
        {
            return Result.Failure(TrainingSessionErrorCodes.AlreadyInvited, "This member already waits for this session.");
        }

        var opening = EnrollmentPeriod!.OpensAt;
        var servedFirst = PriorityServedAt is null || PriorityServedAt == now;
        var deadline = servedFirst && opening - now > FirstPriorityOfferDuration ? now.Add(FirstPriorityOfferDuration) : opening;

        return EnrollmentPeriod.Create(now, deadline).Match(period =>
        {
            PriorityServedAt ??= now;
            var offer = WaitingEntry.Join(member, ++LastWaitingPosition, requestedAt);
            offer.ServeFirst(priorityEndsAt, deadline);
            _waitingEntries.Add(offer);
            AddDomainEvent(new SeatOfferedDomainEvent(Id, offer.Id, member, period));
            return Result.Success();
        }, Result.Failure);
    }

    /// <summary>
    /// Uses up the priority a member has through this session, because another one offered them a seat or gave
    /// them one. Their place in a list still running stays. A request that outlived its session, or a seat held
    /// here before the opening, is released.
    /// </summary>
    /// <param name="member">The member.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success: nothing refuses it today, and somebody who does not wait here changes nothing.</returns>
    internal Result SpendPriority(UserId member, DateTimeOffset now)
    {
        if (!_waitingEntries.Exists(entry => entry.Member == member))
        {
            return Result.Success();
        }

        AdvanceWaitingList(now);
        if (_waitingEntries.Find(entry => entry.Member == member) is { } entry)
        {
            if (entry.IsPriorityOffer || RequestsOutliveIt(now))
            {
                _waitingEntries.Remove(entry);
            }
            else
            {
                entry.SpendPriority();
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// The offers members left without an answer here, each with the deadline they let pass. A worker that is late has
    /// not removed them yet.
    /// </summary>
    internal IEnumerable<DeclinedOffer> UnansweredOffers(DateTimeOffset now)
        => _waitingEntries.Where(entry => LeftUnanswered(entry, now)).Select(entry => DeclinedOffer.By(entry.Member, entry.ExpiresAt!.Value));

    /// <summary>
    /// Ends the request a member had made here, because they declined a seat in another session of the training or left
    /// it without an answer (WAI-16). One made since then is new and stays.
    /// </summary>
    /// <remarks>
    /// A seat they can still answer for here stays until its own deadline: they may have declined the other one because
    /// they prefer this one. It no longer stands for a request, so a cancellation or the close gives nothing back.
    /// </remarks>
    /// <param name="refusal">Who declined, and the instant that counts.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success: nothing refuses it today, and somebody who does not wait here changes nothing.</returns>
    internal Result EndRequest(DeclinedOffer refusal, DateTimeOffset now)
    {
        EndUnansweredOffers(now);
        if (_waitingEntries.Find(entry => refusal.Ends(entry.Member, entry.RequestedAt)) is { } request)
        {
            if (request.ExpiresAt > now)
            {
                request.EndRequest();
            }
            else
            {
                _waitingEntries.Remove(request);
            }
        }

        AdvanceWaitingList(now);
        return Result.Success();
    }

    // A session that begins, is called off or closes to newcomers serves nobody from its list any more.
    private bool RequestsOutliveIt(DateTimeOffset now)
        => Status != TrainingSessionStatus.Published || KeptForItsParticipants || HasBegun(now);

    // An offer the member let pass, or a request already used, keeps nothing. One the close cut short does (WAI-07).
    private bool KeepsItsRequest(WaitingEntry entry, DateTimeOffset now)
        => entry is { RequestedAt: not null, PrioritySpent: false } && !LeftUnanswered(entry, now) && EndOf(entry) > now;

    // The end recorded once the session is over, or the one its occurrences give until then.
    private DateTimeOffset? EndOf(WaitingEntry entry) => entry.PriorityEndsAt ?? WaitingPriorityEndsAt;

    private void KeepTheRequests(DateTimeOffset now)
    {
        _waitingEntries.RemoveAll(entry => !KeepsItsRequest(entry, now));
        _waitingEntries.ForEach(entry => entry.OutliveTheSession(WaitingPriorityEndsAt!.Value));
    }

    // The member was told a deadline that depends on the opening, and was promised this session.
    private Result EnsureNoPrioritySeatIsHeld(DateTimeOffset now)
        => _waitingEntries.Exists(entry => entry.IsPriorityOffer && entry.ExpiresAt > now)
            ? Result.Failure(TrainingSessionErrorCodes.SeatsHeldForPriority,
                "A member of an earlier waiting list holds a seat until they answer or enrollment opens.")
            : Result.Success();
}
