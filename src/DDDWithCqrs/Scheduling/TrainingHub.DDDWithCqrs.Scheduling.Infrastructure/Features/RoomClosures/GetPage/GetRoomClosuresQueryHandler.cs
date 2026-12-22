using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetPage;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.RoomClosures.GetPage;

/// <summary>Runs <see cref="GetRoomClosuresQuery"/> through the reading both stacks share.</summary>
/// <param name="closures">The reading.</param>
public sealed class GetRoomClosuresQueryHandler(IRoomClosureQuery closures)
    : IQueryHandler<GetRoomClosuresQuery, PagedResult<RoomClosureDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<RoomClosureDto>> Handle(GetRoomClosuresQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await closures.GetPageAsync(request.Paging, cancellationToken);
    }
}
