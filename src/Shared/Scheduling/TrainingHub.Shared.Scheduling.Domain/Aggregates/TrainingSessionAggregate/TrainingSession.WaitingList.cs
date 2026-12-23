using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

public sealed partial class TrainingSession
{
    /// <summary>How long a seat offered while enrollment is open stays reserved, unless the close comes first.</summary>
    /// <remarks>
    /// Three days are seventy-two elapsed hours, whatever the clocks do in between (ADR 0210). An offer keeps
    /// the deadline it was given, so changing this value changes only the offers made afterwards.
    /// </remarks>
    public static readonly TimeSpan SeatOfferDuration = TimeSpan.FromDays(3);

    /// <summary>How long an invitation sent after the close stays reserved, unless the first class starts sooner (ADR 0192).</summary>
    public static readonly TimeSpan LateInvitationDuration = TimeSpan.FromHours(24);

    private readonly List<WaitingEntry> _waitingEntries = [];

    private readonly List<LateApproval> _lateApprovals = [];

    /// <summary>Recorded exceptions, including those whose offers are no longer live.</summary>
    public IReadOnlyCollection<LateApproval> LateApprovals => _lateApprovals.AsReadOnly();

    /// <summary>Requests, including priority retained at closing. A member rejoining receives a new identity and goes to the back.</summary>
    public IReadOnlyCollection<WaitingEntry> WaitingEntries => _waitingEntries.AsReadOnly();

    /// <summary>The last position assigned under the session's row version.</summary>
    public long LastWaitingPosition { get; private set; }

    /// <summary>
    /// Reserves one place after closing. A null member selects the oldest outstanding request.
    /// The caller's ownership is checked by the application before this decision.
    /// </summary>
    public Result InviteAfterClose(UserId? member, DeliveryChoice choice, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return EnsurePublished()
            .Bind(EnsureItTakesNewParticipants)
            .Bind(() => EnsureLateAdmission(now))
            .Bind(() => EnsureTheSeatIsOffered(choice))
            .Bind(() => EnsureNotAlreadyInvited(member, now))
            .Bind(() => EnsureRoomForEveryOccurrence(choice, now))
            .Bind(() => InviteNext(member, choice, now));
    }

    private Result EnsureLateAdmission(DateTimeOffset now)
        => EnrollmentPeriod is not null && EnrollmentPeriod.HasClosedAt(now)
            && (EnrollmentSettled || MeetsMinimum) && FirstScheduledStart > now && !HasBegun(now)
            ? Result.Success()
            : Result.Failure(TrainingSessionErrorCodes.LateAdmissionUnavailable,
                "Late admission requires a successful close and a future start.");

    // Asked before the room, because the member's own invitation may hold its last seat. The next
    // waiting request never holds one, so an invitation naming nobody has nothing to check.
    private Result EnsureNotAlreadyInvited(UserId? member, DateTimeOffset now)
        => member is not null && _waitingEntries.Exists(entry => entry.Member == member && entry.ExpiresAt > now)
            ? Result.Failure(TrainingSessionErrorCodes.AlreadyInvited, "This member already holds an invitation.")
            : Result.Success();

    private Result InviteNext(UserId? member, DeliveryChoice choice, DateTimeOffset now)
    {
        var next = choice == DeliveryChoice.Onsite
            ? _waitingEntries.Where(HasPriority).MinBy(entry => entry.Position)
            : null;
        // An unsolicited remote offer must never erase a member's priority for the room.
        if ((next is not null && member is not null && next.Member != member)
            || (choice == DeliveryChoice.Remote && _waitingEntries.Exists(entry => entry.Member == member && HasPriority(entry))))
        {
            return Result.Failure(TrainingSessionErrorCodes.WaitingPriority, "Invite the next waiting member first.");
        }

        var recipient = next?.Member ?? member;
        if (recipient is null)
        {
            return Result.Failure(TrainingSessionErrorCodes.NobodyWaiting, "Nobody is waiting.");
        }

        var start = FirstScheduledStart!.Value;
        var deadline = start - now > LateInvitationDuration ? now.Add(LateInvitationDuration) : start;
        return EnrollmentPeriod.Create(now, deadline).Match(period =>
        {
            // As with a post-close withdrawal, settle the reached minimum before changing anything.
            EnrollmentSettled = true;
            AdvanceWaitingList(now);
            _waitingEntries.RemoveAll(item => item.Member == recipient);
            // Give the invitation a new identity. A link from before closing can never accept it.
            var offer = WaitingEntry.Join(recipient, ++LastWaitingPosition);
            offer.OfferUntil(deadline);
            _waitingEntries.Add(offer);
            _lateApprovals.Add(LateApproval.For(offer, choice, TrainerId, now));
            AddDomainEvent(new SeatOfferedDomainEvent(Id, offer.Id, recipient, period));
            return Result.Success();
        }, Result.Failure);
    }

    // An ordinary offer cut short by closing preserves the member's place, never its link.
    private bool HasPriority(WaitingEntry entry)
        => entry.ExpiresAt is null || entry.ExpiresAt == EnrollmentPeriod!.ClosesAt;

    internal Result JoinWaitingList(UserId member, DateTimeOffset now)
    {
        return EnsurePublished()
            .Bind(EnsureItTakesNewParticipants)
            .Bind(() => EnsureEnrollmentIsOpen(now))
            .Bind(() => EnsureTheSeatIsOffered(DeliveryChoice.Onsite))
            .Bind(() => RoomForAnother(now)
                ? Result.Failure(TrainingSessionErrorCodes.RoomAvailable, "A seat is available. Enroll directly.")
                : Result.Success())
            .Tap(() =>
            {
                AdvanceWaitingList(now);
                if (!_waitingEntries.Exists(entry => entry.Member == member))
                {
                    _waitingEntries.Add(WaitingEntry.Join(member, ++LastWaitingPosition));
                }
            });
    }

    /// <summary>Releases only this member's particular entry. A stale link cannot cancel a later request.</summary>
    public Result LeaveWaitingList(UserId member, WaitingEntryId entryId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(entryId);

        if (_waitingEntries.RemoveAll(entry => entry.Member == member && entry.Id == entryId) == 0)
        {
            return Result.Failure(ErrorCodes.NotFound, "Waiting entry not found.");
        }

        AdvanceWaitingList(now);
        return Result.Success();
    }

    /// <summary>Expires offers and allocates any released places at the worker's single instant.</summary>
    public Result ExpireOffers(DateTimeOffset now)
    {
        AdvanceWaitingList(now);
        return Result.Success();
    }

    internal Result TakeOfferedSeat(UserId member, WaitingEntryId entryId, EnrollmentId enrollmentId,
        DateTimeOffset now, Func<Result> checkAvailability, LateOfferRevision? reviewedOffer)
    {
        var entry = _waitingEntries.Find(item => item.Member == member && item.Id == entryId);
        if (entry?.ExpiresAt is null)
        {
            return Result.Failure(ErrorCodes.NotFound, "Seat offer not found.");
        }

        if (entry.ExpiresAt <= now)
        {
            return Result.Failure(TrainingSessionErrorCodes.OfferExpired, "This offer has expired.");
        }

        var approval = _lateApprovals.Find(item => item.OfferId == entryId);
        var choice = approval?.Seat ?? DeliveryChoice.Onsite;
        return EnsurePublished()
            .Bind(EnsureItTakesNewParticipants)
            .Bind(() => approval is null ? EnsureEnrollmentIsOpen(now) : EnsureLateAdmission(now))
            .Bind(() => EnsureTheSeatIsOffered(choice))
            .Bind(() => choice == DeliveryChoice.Onsite && FreePlaces < ReservedOnsite(now)
                ? Result.Failure(TrainingSessionErrorCodes.SeatsExhausted, "There is no seat left.")
                : Result.Success())
            .Bind(() => approval is not null && reviewedOffer != LateOfferRevision.For(this, approval)
                ? Result.Failure(EnrollmentErrorCodes.OfferChanged, "Review the current invitation before accepting.")
                : Result.Success())
            .Bind(checkAvailability)
            .Tap(() =>
            {
                approval?.Accept(enrollmentId, now);
                _waitingEntries.Remove(entry);
                TakeSeat(choice);
                AdvanceWaitingList(now);
            });
    }

    internal Result ReleaseWaitingEntry(UserId member, DateTimeOffset now)
    {
        _waitingEntries.RemoveAll(item => item.Member == member);
        AdvanceWaitingList(now);
        return Result.Success();
    }

    private void TakeSeat(DeliveryChoice choice)
    {
        Occupancy = Occupancy.WithOneMore(choice);
        _occurrences.ForEach(occurrence => occurrence.TakeSeat(choice));
        HasEverHadAnEnrollment = true;
    }

    private int ReservedOnsite(DateTimeOffset now)
        => _waitingEntries.Count(entry => entry.ExpiresAt > now &&
            !_lateApprovals.Exists(item => item.OfferId == entry.Id && item.Seat == DeliveryChoice.Remote));

    // Until a late worker advances the list, a waiting successor already has priority over a walk-in. Whoever takes the
    // place held for them in the room follows only the offers made and the requests before their own (ENR-103).
    private int ProtectedPlaces(DateTimeOffset now, UserId? holder = null)
    {
        if (_waitingEntries.Count == 0 || EnrollmentPeriod is null)
        {
            return 0;
        }

        if (EnrollmentPeriod.HasClosedAt(now))
        {
            return ReservedOnsite(now);
        }

        var own = holder is null ? null : _waitingEntries.Find(entry => entry.Member == holder && entry.ExpiresAt is null);
        var eligible = _waitingEntries.Count(entry => entry.ExpiresAt is null
            ? own is null || entry.Position < own.Position
            : entry.ExpiresAt > now);
        return Math.Min(eligible, FreePlaces);
    }

    // A member enrolls for every occurrence, so the one with the fewest seats left decides (ADR 0142).
    // Each is counted in its own room (ADR 0195).
    private int FreePlaces => _occurrences
        .Select(occurrence => (DeliveryOf(occurrence)?.OnsiteCapacity?.Seats ?? 0) - occurrence.Occupancy.Onsite)
        .DefaultIfEmpty(Delivery?.OnsiteCapacity?.Seats ?? 0)
        .Min();

    private bool RoomForAnother(DateTimeOffset now, UserId? holder = null) => FreePlaces > ProtectedPlaces(now, holder);

    private void AdvanceWaitingList(DateTimeOffset now)
    {
        if (_waitingEntries.Count == 0)
        {
            return;
        }

        if (Status != TrainingSessionStatus.Published || KeptForItsParticipants
            || EnrollmentPeriod is null || HasBegun(now))
        {
            _waitingEntries.Clear();
            return;
        }

        if (EnrollmentPeriod.HasClosedAt(now))
        {
            _waitingEntries.RemoveAll(entry => !HasPriority(entry) && entry.ExpiresAt <= now);
            return;
        }

        _waitingEntries.RemoveAll(entry => entry.ExpiresAt <= now);
        var available = FreePlaces - _waitingEntries.Count(entry => entry.ExpiresAt.HasValue);
        if (available <= 0)
        {
            return;
        }

        // The invited member's personal enrollment period can only narrow the public one.
        var deadline = EnrollmentPeriod.ClosesAt - now > SeatOfferDuration ? now.Add(SeatOfferDuration) : EnrollmentPeriod.ClosesAt;
        var period = EnrollmentPeriod.Create(now, deadline).Match(
            value => value,
            _ => throw new InvalidOperationException("An open session must allow time to accept."));
        foreach (var entry in _waitingEntries.Where(item => item.ExpiresAt is null).OrderBy(item => item.Position).Take(available))
        {
            entry.OfferUntil(deadline);
            AddDomainEvent(new SeatOfferedDomainEvent(Id, entry.Id, entry.Member, period));
        }
    }
}
