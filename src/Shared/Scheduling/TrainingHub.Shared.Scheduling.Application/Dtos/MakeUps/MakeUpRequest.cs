namespace TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

/// <summary>What a participant asks for: the class they missed, and the one they would like, if any.</summary>
/// <param name="EnrollmentId">Their enrollment.</param>
/// <param name="TrainingOccurrenceId">The class they were marked absent from.</param>
/// <param name="WishedClass">The class they would like, or <see langword="null"/> to leave the choice to the trainer.</param>
public sealed record MakeUpRequest(Guid EnrollmentId, Guid TrainingOccurrenceId, MakeUpClassRequest? WishedClass);

/// <summary>One class of another session.</summary>
/// <param name="TrainingSessionId">The session.</param>
/// <param name="TrainingOccurrenceId">The class.</param>
public sealed record MakeUpClassRequest(Guid TrainingSessionId, Guid TrainingOccurrenceId);

/// <summary>What a participant confirms, as they read it.</summary>
/// <param name="ExpectedStart">The start they were shown.</param>
/// <param name="Seat">The seat they choose for that class.</param>
/// <param name="TravelAcknowledgment">The reference of the travel warning they accept, if any.</param>
public sealed record MakeUpConfirmationRequest(DateTimeOffset ExpectedStart, string Seat, string? TravelAcknowledgment);
