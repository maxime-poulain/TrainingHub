using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads the current request of one member for display or invitation delivery.</summary>
public interface IWaitingEntryQuery
{
    /// <summary>Never returns a closed or expired request.</summary>
    Task<WaitingEntryDto?> GetAsync(
        Guid trainingSessionId, Guid memberId, DateTimeOffset now, CancellationToken cancellationToken = default);
}
