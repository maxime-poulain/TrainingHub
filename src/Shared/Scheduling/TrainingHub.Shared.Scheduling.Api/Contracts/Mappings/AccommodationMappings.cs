using TrainingHub.Shared.Scheduling.Api.Contracts.Accommodations;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Publishes the accommodation requests of a session, for those who must act on them.</summary>
public static class AccommodationMappings
{
    /// <summary>Publishes one page of requests.</summary>
    /// <param name="requests">The read models.</param>
    /// <returns>The contracts.</returns>
    public static List<AccommodationRequestHttpResponse> ToHttp(this IEnumerable<AccommodationRequestDto> requests)
    {
        ArgumentNullException.ThrowIfNull(requests);

        return
        [
            .. requests.Select(request => new AccommodationRequestHttpResponse
            {
                EnrollmentId = request.EnrollmentId,
                Firstname = request.Firstname,
                Lastname = request.Lastname,
                Needs = [.. request.Needs],
                RequestedAt = request.RequestedAt,
                Classes =
                [
                    .. request.Classes.Select(day => new AccommodatedOccurrenceHttpResponse
                    {
                        OccurrenceId = day.OccurrenceId,
                        StartsAt = day.StartsAt,
                        EndsAt = day.EndsAt,
                        AwaitsNewDate = day.AwaitsNewDate,
                        Seat = day.Seat,
                        PlaceChanged = day.PlaceChanged
                    })
                ]
            })
        ];
    }
}
