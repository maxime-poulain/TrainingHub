using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.RoomClosureServices;

/// <inheritdoc />
public sealed class RoomClosureApplicationService(RoomClosureChange change, IRoomClosureQuery closures)
    : IRoomClosureApplicationService
{
    /// <inheritdoc />
    public async Task<Result<Guid>> CreateAsync(RoomClosureRequest request, CancellationToken cancellationToken = default)
    {
        var id = RoomClosureId.Generate();
        var result = await change.DeclareAsync(id, request, cancellationToken);

        return result.Match(() => Result<Guid>.Success(id.Value), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    public Task<Result> LiftAsync(Guid roomClosureId, CancellationToken cancellationToken = default)
        => change.LiftAsync(roomClosureId, cancellationToken);

    /// <inheritdoc />
    public Task<PagedResult<RoomClosureDto>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default)
        => closures.GetPageAsync(paging, cancellationToken);

    /// <inheritdoc />
    public Task<RoomClosureDto?> GetByIdAsync(Guid roomClosureId, CancellationToken cancellationToken = default)
        => closures.GetByIdAsync(roomClosureId, cancellationToken);
}
