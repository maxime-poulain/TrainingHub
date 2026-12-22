using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// Builds a <see cref="DeliveryConfiguration"/> from the parts a trainer fills in, once for both
/// stacks.
/// </summary>
/// <remarks>
/// <para>
/// Every part is asked of its own value object and every refusal is gathered, so a trainer who got
/// three fields wrong hears about the three at once. Which parts a mode needs is not decided here:
/// a part that is sent is built, a part that is not is absent, and
/// <see cref="DeliveryConfiguration.Create"/> refuses what is missing or out of place.
/// </para>
/// <para>
/// A place and a remote room each arrive whole or not at all, as <see cref="TrainingLocationParts"/>
/// and <see cref="RemoteAccessParts"/>, so whether one was sent is never guessed from which of its
/// fields happen to be filled.
/// </para>
/// </remarks>
public static class DeliveryConfigurationFactory
{
    /// <summary>
    /// Builds the delivery configuration the parts describe.
    /// </summary>
    /// <param name="mode">The name of the delivery mode.</param>
    /// <param name="place">The place, when one was sent.</param>
    /// <param name="onsiteCapacity">The seats of the room.</param>
    /// <param name="remoteRoom">The remote room, when one was sent.</param>
    /// <returns>The configuration, or every refusal of every part.</returns>
    public static Result<DeliveryConfiguration> Create(
        string mode,
        TrainingLocationParts? place,
        int? onsiteCapacity,
        RemoteAccessParts? remoteRoom)
    {
        var errors = new ErrorCollection();

        DeliveryMode? deliveryMode = null;
        DeliveryMode.Create(mode).Switch(value => deliveryMode = value, errors.AddErrors);

        var location = place is null ? null : Place(place, errors);
        var onsiteSeats = Seats(onsiteCapacity, errors);
        var remoteAccess = remoteRoom is null ? null : RemoteRoom(remoteRoom, errors);

        return errors.Any()
            ? Result<DeliveryConfiguration>.Failure(errors)
            : DeliveryConfiguration.Create(deliveryMode!, location, onsiteSeats, remoteAccess);
    }

    /// <summary>
    /// Builds the venue one occurrence is moved to (ADR 0195).
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="onsiteCapacity">The seats of its room.</param>
    /// <returns>The venue, or every refusal of every part.</returns>
    public static Result<OccurrenceVenue> CreateVenue(TrainingLocationParts place, int onsiteCapacity)
    {
        ArgumentNullException.ThrowIfNull(place);

        var errors = new ErrorCollection();
        var location = Place(place, errors);
        var seats = Seats(onsiteCapacity, errors);

        return errors.Any()
            ? Result<OccurrenceVenue>.Failure(errors)
            : OccurrenceVenue.Create(location!, seats!);
    }

    private static TrainingLocation? Place(TrainingLocationParts place, ErrorCollection errors)
    {
        PostalAddress? address = null;
        VenueName? name = null;
        RoomCode? room = null;
        AccessInstructions? instructions = null;

        PostalAddress.Create(place.Street, place.PostalCode, place.City)
            .Switch(value => address = value, errors.AddErrors);

        if (place.VenueName is not null)
        {
            VenueName.Create(place.VenueName).Switch(value => name = value, errors.AddErrors);
        }

        if (place.RoomCode is not null)
        {
            RoomCode.Create(place.RoomCode).Switch(value => room = value, errors.AddErrors);
        }

        if (place.AccessInstructions is not null)
        {
            AccessInstructions.Create(place.AccessInstructions).Switch(value => instructions = value, errors.AddErrors);
        }

        TrainingLocation? location = null;

        if (address is not null)
        {
            TrainingLocation.Create(address, name, instructions, room).Switch(value => location = value, errors.AddErrors);
        }

        return location;
    }

    private static RemoteAccess? RemoteRoom(RemoteAccessParts remoteRoom, ErrorCollection errors)
    {
        AccessInstructions? instructions = null;

        if (remoteRoom.Instructions is not null)
        {
            AccessInstructions.Create(remoteRoom.Instructions).Switch(value => instructions = value, errors.AddErrors);
        }

        RemoteAccess? remoteAccess = null;
        RemoteAccess.Create(remoteRoom.Url, instructions).Switch(value => remoteAccess = value, errors.AddErrors);

        return remoteAccess;
    }

    private static Capacity? Seats(int? seats, ErrorCollection errors)
    {
        if (seats is null)
        {
            return null;
        }

        Capacity? capacity = null;
        Capacity.Create(seats.Value).Switch(value => capacity = value, errors.AddErrors);

        return capacity;
    }
}
