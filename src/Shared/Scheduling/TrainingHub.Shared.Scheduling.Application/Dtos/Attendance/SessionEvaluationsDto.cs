namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>Trainer-only evaluation data for a session.</summary>
public sealed class SessionEvaluationsDto
{
    /// <summary>Attendees by occurrence.</summary>
    public required IReadOnlyList<ParticipantEvaluationDto> Entries { get; init; }
}
