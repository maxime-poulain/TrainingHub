using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// What a participant and a trainer read of the make-ups, for both stacks (ADR 0200).
/// </summary>
/// <remarks>
/// A make-up joins two sessions and the sheet of the second one, none of which its aggregate holds.
/// </remarks>
public interface IMakeUpQuery
{
    /// <summary>Reads the make-ups of one enrollment, oldest first.</summary>
    /// <param name="enrollmentId">The enrollment, whose owner the caller already checked.</param>
    /// <param name="now">The instant the statuses are read at.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The make-ups.</returns>
    Task<IReadOnlyList<MakeUpDto>> GetByEnrollmentAsync(Guid enrollmentId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Pages the classes a participant may wish for: dated ones of the same training, in other published
    /// sessions, that start within ninety days of the missed class. Seats are checked later.
    /// </summary>
    /// <param name="caller">The participant.</param>
    /// <param name="enrollmentId">Their enrollment.</param>
    /// <param name="trainingOccurrenceId">The missed class.</param>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The classes, soonest first, or <see langword="null"/> when the enrollment or its class is not the caller's.</returns>
    Task<PagedResult<MakeUpClassDto>?> GetClassesAsync(
        ICurrentUserService caller, Guid enrollmentId, Guid trainingOccurrenceId, PageRequest paging, CancellationToken cancellationToken);

    /// <summary>
    /// Pages what is open for the trainings a trainer gives in published sessions: requests to answer,
    /// proposals to be confirmed, and places booked in classes to come.
    /// </summary>
    /// <param name="caller">The trainer.</param>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The make-ups, oldest request first.</returns>
    Task<PagedResult<MakeUpRequestDto>> GetForTrainerAsync(ICurrentUserService caller, PageRequest paging, CancellationToken cancellationToken);
}
