using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetById;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.RoomClosures.GetById;

/// <summary>Runs <see cref="GetRoomClosureByIdQuery"/> through the reading both stacks share.</summary>
/// <param name="closures">The reading.</param>
public sealed class GetRoomClosureByIdQueryHandler(IRoomClosureQuery closures)
    : IQueryHandler<GetRoomClosureByIdQuery, RoomClosureDto?>
{
    /// <inheritdoc />
    public async ValueTask<RoomClosureDto?> Handle(GetRoomClosureByIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await closures.GetByIdAsync(request.RoomClosureId, cancellationToken);
    }
}
