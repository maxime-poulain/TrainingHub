namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// A survey that waits for a participant's answer, or already has it.
/// </summary>
/// <param name="EnrollmentId">The enrollment invited.</param>
/// <param name="ParticipantId">The account that holds it.</param>
/// <param name="ClosesAt">The first instant at which an answer is refused.</param>
/// <param name="Answered">Whether this enrollment has answered. What it answered is known to nobody.</param>
public sealed record FeedbackInvitationDto(Guid EnrollmentId, Guid ParticipantId, DateTimeOffset ClosesAt, bool Answered);
