using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// Reads who is asked for their opinion of a completed session while its survey is open, and who gave it.
/// </summary>
/// <remarks>
/// A read port, because the thank-you email is written by a consumer, which reads no aggregate, and because both
/// stacks show a participant the same invitation. The attendance sheets answer who was present at a class.
/// </remarks>
public interface IFeedbackInvitationQuery
{
    /// <summary>
    /// Reads the invitations of some enrollments, by enrollment. An enrollment that is not invited to
    /// an open survey and gave no answer is absent.
    /// </summary>
    /// <param name="enrollmentIds">The enrollments asked about.</param>
    /// <param name="now">The instant of the read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The invitations found.</returns>
    Task<IReadOnlyDictionary<Guid, FeedbackInvitationDto>> GetByEnrollmentIdsAsync(
        IReadOnlyCollection<Guid> enrollmentIds, DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the invitations of a session, by the account that holds the enrollment.
    /// </summary>
    /// <param name="trainingSessionId">The completed session.</param>
    /// <param name="now">The instant of the read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The invitations found. Once the survey has closed, only whoever answered has one.</returns>
    Task<IReadOnlyDictionary<Guid, FeedbackInvitationDto>> GetByTrainingSessionIdAsync(
        Guid trainingSessionId, DateTimeOffset now, CancellationToken cancellationToken = default);
}
