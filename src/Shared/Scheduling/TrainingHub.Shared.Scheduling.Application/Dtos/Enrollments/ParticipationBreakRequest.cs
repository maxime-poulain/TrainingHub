namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>The break a participant asks for, on the dates they read (ADR 0199).</summary>
/// <param name="Occurrences">The occurrences to miss.</param>
/// <param name="ReturnOccurrence">The occurrence they come back for.</param>
public sealed record ParticipationBreakRequest(
    IReadOnlyCollection<BreakOccurrenceRequest> Occurrences, BreakOccurrenceRequest ReturnOccurrence);

/// <summary>An occurrence as the participant read it.</summary>
/// <param name="TrainingOccurrenceId">The occurrence.</param>
/// <param name="ExpectedStart">The start they were shown.</param>
public sealed record BreakOccurrenceRequest(Guid TrainingOccurrenceId, DateTimeOffset ExpectedStart);
