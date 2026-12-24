using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How a session is delivered, with everything that mode needs and nothing it does not: a place
/// and its capacity, a remote room, or both.
/// </summary>
/// <remarks>
/// <para>
/// One value rather than a mode beside four optional fields on the session: the factory is the
/// only way in and it refuses every mismatch, so an on-site session with no place, or a remote
/// one that still carries a room's capacity, never reaches a session.
/// </para>
/// <para>
/// Only the room has a capacity: it holds so many chairs, and a remote room holds whoever joins
/// it. So a remote session seats everybody who asks, and a hybrid one refuses a seat in the room
/// once the room is full while it still takes remote participants (ADR 0141).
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

    private DeliveryConfiguration(
        DeliveryMode mode,
        TrainingLocation? location,
        Capacity? onsiteCapacity,
        RemoteAccess? remoteAccess)
    {
        Mode = mode;
        Location = location;
        OnsiteCapacity = onsiteCapacity;
        RemoteAccess = remoteAccess;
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
    /// <returns>The value, or every part that is missing or out of place.</returns>
    public static Result<DeliveryConfiguration> Create(
        DeliveryMode mode,
        TrainingLocation? location = null,
        Capacity? onsiteCapacity = null,
        RemoteAccess? remoteAccess = null)
    {
        ArgumentNullException.ThrowIfNull(mode);

        var errors = new ErrorCollection();
        var onsite = mode != DeliveryMode.Remote;
        var remote = mode != DeliveryMode.Onsite;

        Check(
            location,
            onsite,
            "A session with seats in a room needs a place.",
            "A remote session has no use for a place.",
            errors);
        Check(
            onsiteCapacity,
            onsite,
            "A session with seats in a room needs a capacity for that room.",
            "A remote session has no use for the capacity of a room.",
            errors);
        Check(
            remoteAccess,
            remote,
            "A session with remote seats needs a remote room.",
            "An onsite session has no use for a remote room.",
            errors);

        return errors.ToResult(new DeliveryConfiguration(mode, location, onsiteCapacity, remoteAccess));
    }

    /// <summary>
    /// Whether the session offers a kind of seat: one in the room when it has a room, a remote one
    /// when it has a remote room.
    /// </summary>
    /// <param name="choice">The kind of seat.</param>
    /// <returns><see langword="true"/> when a participant may ask for that kind of seat.</returns>
    public bool Offers(DeliveryChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);

        return choice == DeliveryChoice.Onsite ? OnsiteCapacity is not null : RemoteAccess is not null;
    }

    /// <summary>
    /// Whether the session can seat a number of participants: always when it has a remote room,
    /// which has no capacity, and within the room's seats otherwise.
    /// </summary>
    /// <param name="participants">How many participants.</param>
    /// <returns><see langword="true"/> when that many participants can each hold a seat.</returns>
    public bool CanSeat(int participants)
        => RemoteAccess is not null || participants <= (OnsiteCapacity?.Seats ?? 0);

    /// <summary>
    /// The same delivery, for an occurrence held in another place (ADR 0195).
    /// </summary>
    /// <remarks>
    /// Only the place and the seats of its room differ. A remote delivery has neither, and stays as
    /// it is.
    /// </remarks>
    /// <param name="venue">Where the occurrence is held, or <see langword="null"/> for the usual place.</param>
    /// <returns>How that occurrence is delivered.</returns>
    public DeliveryConfiguration At(OccurrenceVenue? venue)
        => venue is null || Mode == DeliveryMode.Remote
            ? this
            : new DeliveryConfiguration(Mode, venue.Location, venue.Capacity, RemoteAccess);

    private static void Check(object? part, bool needed, ErrorSentence missing, ErrorSentence unexpected, ErrorCollection errors)
    {
        if (needed && part is null)
        {
            errors.Add(TrainingSessionErrorCodes.InvalidDelivery, missing);
        }

        if (!needed && part is not null)
        {
            errors.Add(TrainingSessionErrorCodes.InvalidDelivery, unexpected);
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
    }
}
