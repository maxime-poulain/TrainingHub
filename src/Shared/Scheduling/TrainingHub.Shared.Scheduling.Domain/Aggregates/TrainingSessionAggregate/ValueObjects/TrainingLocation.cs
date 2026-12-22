using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The place where the on-site part of a session is delivered.
/// </summary>
/// <remarks>
/// A value the session carries, not a reference to a catalog of places: no such catalog exists,
/// and a session keeps the address it was sold with whatever later becomes of the building.
/// </remarks>
public sealed class TrainingLocation : ValueObject
{
    /// <summary>
    /// Where the place is.
    /// </summary>
    public PostalAddress Address { get; private init; }

    /// <summary>
    /// What the place is called, or <see langword="null"/> when the address says it all.
    /// </summary>
    public VenueName? VenueName { get; private init; }

    /// <summary>The identity used to reserve a managed room across sessions.</summary>
    public RoomCode? RoomCode { get; private init; }

    /// <summary>
    /// How to get in once there, or <see langword="null"/> when nothing needs saying.
    /// </summary>
    public AccessInstructions? Instructions { get; private init; }

    private TrainingLocation(PostalAddress address, VenueName? venueName, AccessInstructions? instructions, RoomCode? roomCode)
    {
        Address = address;
        VenueName = venueName;
        Instructions = instructions;
        RoomCode = roomCode;
    }

    /// <summary>
    /// Builds a <see cref="TrainingLocation"/> from parts that are already valid.
    /// </summary>
    /// <remarks>
    /// Every rule about a place is today a rule about one of its parts, and each part has already
    /// answered for itself. It answers a result all the same, like every other value object: the
    /// day a place has a rule of its own, no caller changes.
    /// </remarks>
    /// <param name="address">Where the place is.</param>
    /// <param name="venueName">What the place is called, if it has a name.</param>
    /// <param name="instructions">How to get in, if anything needs saying.</param>
    /// <param name="roomCode">The managed room, if any.</param>
    /// <returns>The place.</returns>
    public static Result<TrainingLocation> Create(
        PostalAddress address,
        VenueName? venueName = null,
        AccessInstructions? instructions = null,
        RoomCode? roomCode = null)
    {
        ArgumentNullException.ThrowIfNull(address);

        return Result<TrainingLocation>.Success(new TrainingLocation(address, venueName, instructions, roomCode));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Address;
        yield return VenueName;
        yield return Instructions;
        yield return RoomCode;
    }
}
