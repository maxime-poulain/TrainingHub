namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// A survey that waits for a participant's answer while it is open, or already has it.
/// </summary>
/// <param name="EnrollmentId">The enrollment invited.</param>
/// <param name="ParticipantId">The account that holds it.</param>
/// <param name="ClosesAt">The first instant at which an answer is refused.</param>
/// <param name="Answered">Whether this enrollment has answered.</param>
/// <param name="CanComment">Whether they may write a comment beside their stars.</param>
/// <param name="Removed">Whether the administration removed the answer, so that nothing is left to read or to give.</param>
public sealed record FeedbackInvitationDto(
    Guid EnrollmentId, Guid ParticipantId, DateTimeOffset ClosesAt, bool Answered, bool CanComment = true, bool Removed = false);
