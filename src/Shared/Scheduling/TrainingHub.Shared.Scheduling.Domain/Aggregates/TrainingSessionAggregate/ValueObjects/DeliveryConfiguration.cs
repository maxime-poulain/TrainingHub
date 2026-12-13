using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How a session is delivered, with everything that mode needs and nothing it does not: a place
/// and its capacity, a remote room and its capacity, or both.
/// </summary>
/// <remarks>
/// <para>
/// One value rather than a mode beside four optional fields on the session: the factory is the
/// only way in and it refuses every mismatch, so an on-site session with no place, or a remote
/// one that still carries a room's capacity, never reaches a session.
/// </para>
/// <para>
/// A hybrid session keeps two capacities and they are never added into one pool: a seat in the
/// room does not become a remote seat because the room is full.
/// </para>
/// </remarks>
public sealed class DeliveryConfiguration : ValueObject
{
    /// <summary>
    /// The mode this configuration was built for.
    /// </summary>
    public DeliveryMode Mode { get; private init; }

    /// <summary>
    /// The place, or <see langword="null"/> when the session is remote only.
    /// </summary>
    public TrainingLocation? Location { get; private init; }

    /// <summary>
    /// The seats of the room, or <see langword="null"/> when the session is remote only.
    /// </summary>
    public Capacity? OnsiteCapacity { get; private init; }

    /// <summary>
    /// The remote room, or <see langword="null"/> when the session is on-site only.
    /// </summary>
    public RemoteAccess? RemoteAccess { get; private init; }

    /// <summary>
    /// The seats of the remote room, or <see langword="null"/> when the session is on-site only.
    /// </summary>
    public Capacity? RemoteCapacity { get; private init; }

    /// <summary>
    /// Every seat the session offers, both compartments together.
    /// </summary>
    /// <remarks>
    /// What a minimum number of participants is measured against, and nothing else: an enrollment
    /// is always counted against the compartment it chose.
    /// </remarks>
    public int TotalSeats => (OnsiteCapacity?.Seats ?? 0) + (RemoteCapacity?.Seats ?? 0);

    private DeliveryConfiguration(
        DeliveryMode mode,
        TrainingLocation? location,
        Capacity? onsiteCapacity,
        RemoteAccess? remoteAccess,
        Capacity? remoteCapacity)
    {
        Mode = mode;
        Location = location;
        OnsiteCapacity = onsiteCapacity;
        RemoteAccess = remoteAccess;
        RemoteCapacity = remoteCapacity;
    }

    /// <summary>
    /// Builds a <see cref="DeliveryConfiguration"/> for a mode, from the parts that mode needs.
    /// </summary>
    /// <remarks>
    /// The parts arrive already valid; what is decided here is whether they are the right ones.
    /// A part the mode needs and does not get is a refusal, and so is a part it has no use for:
    /// a remote session handed a room is more likely a mistake about the mode than a room to
    /// ignore. Every mismatch is reported together.
    /// </remarks>
    /// <param name="mode">How the session is delivered.</param>
    /// <param name="location">The place, for an on-site or hybrid session.</param>
    /// <param name="onsiteCapacity">The seats of the room, for an on-site or hybrid session.</param>
    /// <param name="remoteAccess">The remote room, for a remote or hybrid session.</param>
    /// <param name="remoteCapacity">The seats of the remote room, for a remote or hybrid session.</param>
    /// <returns>The value, or every part that is missing or out of place.</returns>
    public static Result<DeliveryConfiguration> Create(
        DeliveryMode mode,
        TrainingLocation? location = null,
        Capacity? onsiteCapacity = null,
        RemoteAccess? remoteAccess = null,
        Capacity? remoteCapacity = null)
    {
        ArgumentNullException.ThrowIfNull(mode);

        var errors = new ErrorCollection();
        var onsite = mode != DeliveryMode.Remote;
        var remote = mode != DeliveryMode.Onsite;

        Check(location, onsite, "a place", mode, errors);
        Check(onsiteCapacity, onsite, "a capacity for the room", mode, errors);
        Check(remoteAccess, remote, "a remote room", mode, errors);
        Check(remoteCapacity, remote, "a capacity for the remote room", mode, errors);

        return errors.ToResult(new DeliveryConfiguration(mode, location, onsiteCapacity, remoteAccess, remoteCapacity));
    }

    /// <summary>
    /// The capacity of the compartment a kind of seat belongs to.
    /// </summary>
    /// <param name="choice">The kind of seat.</param>
    /// <returns>The capacity, or <see langword="null"/> when this session offers no such seat.</returns>
    public Capacity? CapacityFor(DeliveryChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        return choice == DeliveryChoice.Onsite ? OnsiteCapacity : RemoteCapacity;
    }

    private static void Check(object? part, bool needed, string name, DeliveryMode mode, ErrorCollection errors)
    {
        if (needed && part is null)
        {
            errors.Add(TrainingSessionErrorCodes.InvalidDelivery, $"A session delivered {mode} needs {name}.");
        }

        if (!needed && part is not null)
        {
            errors.Add(TrainingSessionErrorCodes.InvalidDelivery, $"A session delivered {mode} has no use for {name}.");
        }
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Mode;
        yield return Location;
        yield return OnsiteCapacity;
        yield return RemoteAccess;
        yield return RemoteCapacity;
    }
}
