using TrainingHub.Shared.Scheduling.Api.Contracts.RoomClosures;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Maps room closures between HTTP and the application.</summary>
public static class RoomClosureMappings
{
    /// <summary>Maps what the administration writes to close rooms.</summary>
    public static RoomClosureRequest ToApplicationRequest(this DeclareRoomClosureHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new RoomClosureRequest(request.Rooms, request.FirstDay!.Value, request.LastDay!.Value, request.Reason);
    }

    /// <summary>Maps one closure.</summary>
    public static RoomClosureHttpResponse ToHttp(this RoomClosureDto closure)
    {
        ArgumentNullException.ThrowIfNull(closure);

        return new RoomClosureHttpResponse
        {
            Id = closure.Id,
            Rooms = closure.Rooms,
            FirstDay = closure.FirstDay,
            LastDay = closure.LastDay,
            Reason = closure.Reason,
            DeclaredBy = closure.DeclaredBy,
            DeclaredAt = closure.DeclaredAt,
            LiftedBy = closure.LiftedBy,
            LiftedAt = closure.LiftedAt,
            InForce = closure.InForce,
            AffectedClasses =
            [
                .. closure.AffectedClasses.Select(affected => new AffectedClassHttpResponse
                {
                    TrainingSessionId = affected.TrainingSessionId,
                    TrainingOccurrenceId = affected.TrainingOccurrenceId,
                    TrainingTitle = affected.TrainingTitle,
                    RoomCode = affected.RoomCode,
                    StartsAt = affected.StartsAt,
                    EndsAt = affected.EndsAt
                })
            ]
        };
    }

    /// <summary>Maps the closures of one page.</summary>
    public static List<RoomClosureHttpResponse> ToHttp(this IEnumerable<RoomClosureDto> closures)
    {
        ArgumentNullException.ThrowIfNull(closures);

        return [.. closures.Select(ToHttp)];
    }
}
