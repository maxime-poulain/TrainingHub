using TrainingHub.DDD.Scheduling.Application.Services.RoomClosureServices;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.RoomClosureServices;

/// <summary>Run every room closure scenario through the classic service.</summary>
public sealed class RoomClosureApplicationServiceTests : RoomClosureChangeTests
{
    /// <inheritdoc />
    protected override Task<Result<Guid>> DeclareAsync(RoomClosureChange change, RoomClosureRequest request)
        => new RoomClosureApplicationService(change, null!).CreateAsync(request);

    /// <inheritdoc />
    protected override Task<Result> LiftAsync(RoomClosureChange change, Guid roomClosureId)
        => new RoomClosureApplicationService(change, null!).LiftAsync(roomClosureId);

    /// <inheritdoc />
    protected override Task<RoomClosureDto?> ReadAsync(RoomClosureQuery query, Guid roomClosureId)
        => new RoomClosureApplicationService(null!, query).GetByIdAsync(roomClosureId);

    /// <inheritdoc />
    protected override Task<PagedResult<RoomClosureDto>> PageAsync(RoomClosureQuery query, PageRequest paging)
        => new RoomClosureApplicationService(null!, query).GetPageAsync(paging);
}
