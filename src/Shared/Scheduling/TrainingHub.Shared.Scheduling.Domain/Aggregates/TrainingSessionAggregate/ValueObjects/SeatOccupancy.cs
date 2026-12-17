using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How many seats of a session are taken, counted in the room and in the remote room.
/// </summary>
/// <remarks>
/// The session keeps the count rather than the enrollments: who enrolled is another aggregate's
/// business, how many seats are left is this one's, and the count is what lets a capacity be
/// enforced inside one consistency boundary. Only the session moves it — nothing outside this
/// assembly can build an occupancy other than <see cref="Empty"/>.
/// </remarks>
public sealed class SeatOccupancy : ValueObject
{
    /// <summary>
    /// No seat taken. Every session starts here.
    /// </summary>
    public static readonly SeatOccupancy Empty = new(0, 0);

    /// <summary>
    /// The seats taken in the room.
    /// </summary>
    public int Onsite { get; private init; }

    /// <summary>
    /// The seats taken in the remote room.
    /// </summary>
    public int Remote { get; private init; }

    /// <summary>
    /// The seats taken in both compartments: how many participants the session has.
    /// </summary>
    public int Total => Onsite + Remote;

    private SeatOccupancy(int onsite, int remote)
    {
        Onsite = onsite;
        Remote = remote;
    }

    /// <summary>
    /// The seats taken in the compartment a kind of seat belongs to.
    /// </summary>
    /// <param name="choice">The kind of seat.</param>
    /// <returns>The number of seats taken.</returns>
    public int TakenFor(DeliveryChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        return choice == DeliveryChoice.Onsite ? Onsite : Remote;
    }

    internal SeatOccupancy WithOneMore(DeliveryChoice choice)
        => choice == DeliveryChoice.Onsite ? new(Onsite + 1, Remote) : new(Onsite, Remote + 1);

    internal SeatOccupancy WithOneFewer(DeliveryChoice choice)
        => choice == DeliveryChoice.Onsite ? new(Onsite - 1, Remote) : new(Onsite, Remote - 1);

    /// <summary>The occupancy with one seat moved from one kind to the other.</summary>
    /// <param name="from">The kind of seat left.</param>
    /// <param name="to">The kind of seat taken.</param>
    /// <returns>The same number of seats, counted where they now are.</returns>
    internal SeatOccupancy WithOneMoved(DeliveryChoice from, DeliveryChoice to)
        => WithOneFewer(from).WithOneMore(to);

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Onsite;
        yield return Remote;
    }
}
