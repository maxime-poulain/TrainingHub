using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The seats taken for one occurrence, and how many of those in the room belong to guests.
/// </summary>
/// <remarks>
/// A guest comes from another session to make up a class, and takes a seat of the room like a
/// participant. They never count toward the minimum, so the room has to know how many of its seats
/// they keep (ADR 0211). One value holds both numbers, and every change of a guest's seat goes
/// through it, so that they cannot disagree. A remote seat needs no such count: that room has no
/// limit (ADR 0141).
/// </remarks>
public sealed class OccurrenceOccupancy : ValueObject
{
    /// <summary>No seat taken. Every occurrence starts here.</summary>
    public static readonly OccurrenceOccupancy Empty = new(0, 0, 0);

    /// <summary>The seats taken in the room, those of the guests included.</summary>
    public int Onsite { get; private init; }

    /// <summary>The seats taken in the remote room, those of the guests included.</summary>
    public int Remote { get; private init; }

    /// <summary>The seats of the room taken by guests, or held for them while they answer.</summary>
    public int OnsiteGuests { get; private init; }

    /// <summary>The seats taken in both rooms: how many people are expected.</summary>
    public int Total => Onsite + Remote;

    private OccurrenceOccupancy(int onsite, int remote, int onsiteGuests)
    {
        Onsite = onsite;
        Remote = remote;
        OnsiteGuests = onsiteGuests;
    }

    /// <summary>The seats taken of one kind.</summary>
    /// <param name="choice">The kind of seat.</param>
    /// <returns>The number of seats taken.</returns>
    public int TakenFor(DeliveryChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        return choice == DeliveryChoice.Onsite ? Onsite : Remote;
    }

    internal OccurrenceOccupancy WithOneMore(DeliveryChoice choice)
        => choice == DeliveryChoice.Onsite ? new(Onsite + 1, Remote, OnsiteGuests) : new(Onsite, Remote + 1, OnsiteGuests);

    internal OccurrenceOccupancy WithOneFewer(DeliveryChoice choice)
        => choice == DeliveryChoice.Onsite ? new(Onsite - 1, Remote, OnsiteGuests) : new(Onsite, Remote - 1, OnsiteGuests);

    internal OccurrenceOccupancy WithOneMoved(DeliveryChoice from, DeliveryChoice to) => WithOneFewer(from).WithOneMore(to);

    internal OccurrenceOccupancy WithAGuest(DeliveryChoice choice)
        => choice == DeliveryChoice.Onsite ? new(Onsite + 1, Remote, OnsiteGuests + 1) : WithOneMore(choice);

    internal OccurrenceOccupancy WithoutAGuest(DeliveryChoice choice)
        => choice == DeliveryChoice.Onsite ? new(Onsite - 1, Remote, OnsiteGuests - 1) : WithOneFewer(choice);

    internal bool HasAGuest(DeliveryChoice choice) => (choice == DeliveryChoice.Onsite ? OnsiteGuests : Remote) > 0;

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Onsite;
        yield return Remote;
        yield return OnsiteGuests;
    }
}
