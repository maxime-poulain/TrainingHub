using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

public sealed partial class TrainingSession
{
    private readonly List<WaitingEntry> _waitingEntries = [];

    /// <summary>Active requests only. A member rejoining receives a new identity and goes to the back.</summary>
    public IReadOnlyCollection<WaitingEntry> WaitingEntries => _waitingEntries.AsReadOnly();

    /// <summary>The last position assigned under the session's row version.</summary>
    public long LastWaitingPosition { get; private set; }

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

    internal Result TakeOfferedSeat(UserId member, WaitingEntryId entryId, DateTimeOffset now)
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

        return EnsurePublished()
            .Bind(EnsureItTakesNewParticipants)
            .Bind(() => EnsureEnrollmentIsOpen(now))
            .Bind(() => EnsureTheSeatIsOffered(DeliveryChoice.Onsite))
            .Bind(() => SeatsTakenAtTheFullestOccurrence() >= Delivery!.OnsiteCapacity!.Seats
                ? Result.Failure(TrainingSessionErrorCodes.SeatsExhausted, "There is no seat left.")
                : Result.Success())
            .Tap(() =>
            {
                _waitingEntries.Remove(entry);
                TakeSeat(DeliveryChoice.Onsite);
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

    // Until a late worker advances the list, a waiting successor already has priority over a walk-in.
    private int ProtectedPlaces(DateTimeOffset now)
    {
        if (_waitingEntries.Count == 0 || EnrollmentPeriod is null || EnrollmentPeriod.HasClosedAt(now))
        {
            return 0;
        }

        var eligible = _waitingEntries.Count(entry => entry.ExpiresAt is null || entry.ExpiresAt > now);
        return Math.Min(eligible, FreePlaces);
    }

    private int FreePlaces => (Delivery?.OnsiteCapacity?.Seats ?? 0) - SeatsTakenAtTheFullestOccurrence();

    private bool RoomForAnother(DateTimeOffset now) => FreePlaces > ProtectedPlaces(now);

    private void AdvanceWaitingList(DateTimeOffset now)
    {
        if (_waitingEntries.Count == 0)
        {
            return;
        }

        if (Status != TrainingSessionStatus.Published || KeptForItsParticipants
            || EnrollmentPeriod is null || EnrollmentPeriod.HasClosedAt(now))
        {
            _waitingEntries.Clear();
            return;
        }

        _waitingEntries.RemoveAll(entry => entry.ExpiresAt <= now);
        if (DatesPending)
        {
            // Keep each place in line but retire the old link and any queued invitation.
            for (var index = 0; index < _waitingEntries.Count; index++)
            {
                var entry = _waitingEntries[index];
                if (entry.ExpiresAt.HasValue)
                {
                    _waitingEntries[index] = WaitingEntry.Join(entry.Member, entry.Position);
                }
            }

            return;
        }

        var available = FreePlaces - _waitingEntries.Count(entry => entry.ExpiresAt.HasValue);
        if (available <= 0)
        {
            return;
        }

        // The invited member's personal enrollment period can only narrow the public one.
        var deadline = EnrollmentPeriod.ClosesAt - now > TimeSpan.FromHours(24) ? now.AddHours(24) : EnrollmentPeriod.ClosesAt;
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
