using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Declare;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetPage;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Lift;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.RoomClosures.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.RoomClosures.GetPage;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Features.RoomClosures;

/// <summary>Run every room closure scenario through the commands and the query handlers.</summary>
public sealed class RoomClosureHandlerTests : RoomClosureChangeTests
{
    /// <inheritdoc />
    protected override async Task<Result<Guid>> DeclareAsync(RoomClosureChange change, RoomClosureRequest request)
    {
        var id = Guid.NewGuid();
        var result = await new DeclareRoomClosureCommandHandler(change)
            .Handle(new DeclareRoomClosureCommand(id, request), CancellationToken.None);

        return result.Match(() => Result<Guid>.Success(id), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    protected override Task<Result> LiftAsync(RoomClosureChange change, Guid roomClosureId)
        => new LiftRoomClosureCommandHandler(change).Handle(new LiftRoomClosureCommand(roomClosureId), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<RoomClosureDto?> ReadAsync(RoomClosureQuery query, Guid roomClosureId)
        => new GetRoomClosureByIdQueryHandler(query).Handle(new GetRoomClosureByIdQuery(roomClosureId), CancellationToken.None).AsTask();

    /// <inheritdoc />
    protected override Task<PagedResult<RoomClosureDto>> PageAsync(RoomClosureQuery query, PageRequest paging)
        => new GetRoomClosuresQueryHandler(query).Handle(new GetRoomClosuresQuery(paging), CancellationToken.None).AsTask();
}
