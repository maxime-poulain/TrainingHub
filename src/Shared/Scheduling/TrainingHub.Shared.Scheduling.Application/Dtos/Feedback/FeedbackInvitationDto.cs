namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// A survey that waits for a participant's answer while it is open, or already has it.
/// </summary>
/// <param name="EnrollmentId">The enrollment invited.</param>
/// <param name="ParticipantId">The account that holds it.</param>
/// <param name="ClosesAt">The first instant at which an answer is refused.</param>
/// <param name="Answered">Whether this enrollment has answered.</param>
/// <param name="CanComment">Whether this participant may answer, with stars or with words, which a suspension forbids.</param>
/// <param name="SuspendedUntil">
/// When this participant may answer surveys again, or <see langword="null"/> when their right to answer is not suspended.
/// </param>
/// <param name="Removed">Whether the administration removed the answer, so that nothing is left to read or to give.</param>
public sealed record FeedbackInvitationDto(
    Guid EnrollmentId,
    Guid ParticipantId,
    DateTimeOffset ClosesAt,
    bool Answered,
    bool CanComment = true,
    DateTimeOffset? SuspendedUntil = null,
    bool Removed = false)
{
    /// <summary>
    /// Whether an email may ask for the answer: none was given, and this participant may give one.
    /// </summary>
    public bool AsksForAnswer => !Answered && CanComment;
}
