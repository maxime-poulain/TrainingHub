using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Factories;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>
/// What both stacks read the same way out of a delivery request: its place and its remote room.
/// </summary>
/// <remarks>
/// Each host builds its own input — a request for the layered service, a command for the CQRS
/// stack — but the two parts it carries are the factory's vocabulary, shared by both, so they are
/// read once here rather than in two mappings that could come to disagree.
/// </remarks>
public static class DeliveryPartsMappings
{
    /// <summary>
    /// Reads the place a request sent.
    /// </summary>
    /// <param name="place">The place as it was bound.</param>
    /// <returns>Its parts, for the domain to judge.</returns>
    public static TrainingLocationParts ToParts(this TrainingSessionPlaceHttpRequest place)
    {
        ArgumentNullException.ThrowIfNull(place);

        return new TrainingLocationParts
        {
            VenueName = place.VenueName,
            RoomCode = place.RoomCode,
            Street = place.Street,
            PostalCode = place.PostalCode,
            City = place.City,
            AccessInstructions = place.AccessInstructions
        };
    }

    /// <summary>
    /// Reads the remote room a request sent.
    /// </summary>
    /// <param name="remoteRoom">The remote room as it was bound.</param>
    /// <returns>Its parts, for the domain to judge.</returns>
    public static RemoteAccessParts ToParts(this TrainingSessionRemoteRoomHttpRequest remoteRoom)
    {
        ArgumentNullException.ThrowIfNull(remoteRoom);

        return new RemoteAccessParts { Url = remoteRoom.Url, Instructions = remoteRoom.Instructions };
    }
}
