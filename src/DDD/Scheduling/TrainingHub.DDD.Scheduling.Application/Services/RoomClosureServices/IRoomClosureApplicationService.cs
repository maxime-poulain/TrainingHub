using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;

namespace TrainingHub.DDD.Scheduling.Application.Services.RoomClosureServices;

/// <summary>The periods during which rooms cannot be booked, as the administration keeps them (ADR 0205).</summary>
public interface IRoomClosureApplicationService
{
    /// <summary>Records a closure of one or several rooms.</summary>
    /// <param name="request">The rooms, the days and the reason.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The identifier of the closure, or why it was refused.</returns>
    Task<Result<Guid>> CreateAsync(RoomClosureRequest request, CancellationToken cancellationToken = default);

    /// <summary>Opens the rooms of a closure again.</summary>
    /// <param name="roomClosureId">The closure.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the closure cannot be lifted.</returns>
    Task<Result> LiftAsync(Guid roomClosureId, CancellationToken cancellationToken = default);

    /// <summary>Pages every closure, the latest period first.</summary>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The closures.</returns>
    Task<PagedResult<RoomClosureDto>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Reads one closure with the classes it affects.</summary>
    /// <param name="roomClosureId">The closure.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The closure, or <see langword="null"/> when there is none.</returns>
    Task<RoomClosureDto?> GetByIdAsync(Guid roomClosureId, CancellationToken cancellationToken = default);
}
