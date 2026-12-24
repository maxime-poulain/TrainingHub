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

    /// <summary>The member's request, and why no new one can be made, if so.</summary>
    Task<WaitingListDto> GetWaitingListAsync(
        Guid trainingSessionId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// The seat held for the member in a session of the training, or their oldest valid request, or
    /// <see langword="null"/> (WAI-14).
    /// </summary>
    Task<WaitingPriorityDto?> GetPriorityAsync(
        Guid trainingId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default);
}
