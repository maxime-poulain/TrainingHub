using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads room closures beside the classes still booked in the rooms they close (ADR 0205).</summary>
public interface IRoomClosureQuery
{
    /// <summary>Pages every closure, the latest period first.</summary>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The closures.</returns>
    Task<PagedResult<RoomClosureDto>> GetPageAsync(PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Reads one closure.</summary>
    /// <param name="roomClosureId">The closure.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The closure, or <see langword="null"/> when there is none.</returns>
    Task<RoomClosureDto?> GetByIdAsync(Guid roomClosureId, CancellationToken cancellationToken = default);
}
