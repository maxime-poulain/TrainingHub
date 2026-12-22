using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads the current request of one member for display or invitation delivery.</summary>
public interface IWaitingEntryQuery
{
    /// <summary>
    /// The member's request, or <see langword="null"/>. An expired offer is never returned. A request
    /// still standing at the close keeps its priority until the first class, without a deadline (WAI-07).
    /// </summary>
    Task<WaitingEntryDto?> GetAsync(
        Guid trainingSessionId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>The member's request, and whether enrollment has closed to new ones.</summary>
    Task<WaitingListDto> GetWaitingListAsync(
        Guid trainingSessionId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default);
}
