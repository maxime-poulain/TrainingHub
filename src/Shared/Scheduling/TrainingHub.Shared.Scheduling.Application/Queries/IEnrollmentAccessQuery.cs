using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Reads how the holder of one enrollment gets into its session, for the confirmation they are
/// mailed (ADR 0138).
/// </summary>
/// <remarks>
/// A read port rather than a repository question, because a consumer of a fact reads no aggregate.
/// It answers through <see cref="Projections.SessionAccess.For"/>, so the mail never says more than
/// the screen: the place or the remote room of the seat, and nothing once the enrollment no longer
/// takes part. Read when the notice is sent, not carried by the fact, so it is the access in force.
/// </remarks>
public interface IEnrollmentAccessQuery
{
    /// <summary>
    /// Reads the access an enrollment's holder may read.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>The access of its seat, or <see langword="null"/> when it reads none.</returns>
    Task<SessionAccessDto?> GetByEnrollmentIdAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the classes an enrollment's holder attends in the room of another place than the usual
    /// one (ADR 0195).
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>Those classes in the order they take place, often none.</returns>
    Task<IReadOnlyList<MovedClassDto>> GetMovedClassesAsync(Guid enrollmentId, CancellationToken cancellationToken = default);
}

/// <summary>
/// One class held elsewhere than its session's usual place, as its onsite participant is told.
/// </summary>
/// <param name="TrainingOccurrenceId">The class.</param>
/// <param name="Notice">When it takes place, and where.</param>
public sealed record MovedClassDto(Guid TrainingOccurrenceId, MovedClassNotice Notice);
