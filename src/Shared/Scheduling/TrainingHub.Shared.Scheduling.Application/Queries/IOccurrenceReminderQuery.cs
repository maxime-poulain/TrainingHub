using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>
/// What a reminder says of an occurrence, as it stands when the reminder is written.
/// </summary>
/// <param name="StartsAt">When the occurrence starts.</param>
/// <param name="EndsAt">When the occurrence ends.</param>
/// <param name="OccurrenceNumber">The position of this occurrence in the session, starting at one.</param>
/// <param name="OccurrenceCount">How many occurrences the session has.</param>
/// <param name="Seat">The kind of seat the enrollment holds for that occurrence, by name.</param>
/// <param name="Access">How to get in from that seat, or <see langword="null"/> when the session says nothing of it.</param>
public sealed record OccurrenceReminderDto(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int OccurrenceNumber,
    int OccurrenceCount,
    string Seat,
    SessionAccessDto? Access);

/// <summary>
/// Answers what to remind an enrollment's holder of, for one occurrence (ADR 0140).
/// </summary>
/// <remarks>
/// A read port of Scheduling's own, answered in its infrastructure, because a consumer reads no
/// aggregate. It is asked when the reminder is written, not when it was found due, so a seat given
/// back, a session canceled or an occurrence removed since then answers nothing, and a moved
/// occurrence answers its new start.
/// </remarks>
public interface IOccurrenceReminderQuery
{
    /// <summary>
    /// Answers the occurrence and the way in from the enrollment's seat, or nothing when the
    /// enrollment is no longer confirmed, its session no longer published, or the occurrence gone.
    /// </summary>
    /// <param name="enrollmentId">The enrollment whose holder is reminded.</param>
    /// <param name="trainingOccurrenceId">The occurrence the reminder is for.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    /// <returns>What the reminder says, or <see langword="null"/> when nothing is to be said.</returns>
    Task<OccurrenceReminderDto?> GetByEnrollmentIdAsync(
        Guid enrollmentId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default);
}
