using Microsoft.Extensions.Localization;
using TrainingHub.GeneratedClients;
using TrainingHub.Translations;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Writes the place of a session or of one of its classes on one line, for its organizers.
/// </summary>
public static class SessionPlaces
{
    /// <summary>
    /// The place's name when it has one, its address, and its room when a code reserves it.
    /// </summary>
    /// <param name="place">The place.</param>
    /// <param name="localizer">The words of the sessions' screens.</param>
    /// <returns>The line.</returns>
    public static string Line(TrainingSessionPlaceHttpResponse place, IStringLocalizer<SessionResources> localizer)
    {
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(localizer);

        string line = place.VenueName is { } name
            ? localizer["PlaceLine", name, place.Street, place.PostalCode, place.City]
            : localizer["PlaceLineUnnamed", place.Street, place.PostalCode, place.City];

        return place.RoomCode is { } room ? localizer["PlaceLineWithRoom", line, room] : line;
    }
}
