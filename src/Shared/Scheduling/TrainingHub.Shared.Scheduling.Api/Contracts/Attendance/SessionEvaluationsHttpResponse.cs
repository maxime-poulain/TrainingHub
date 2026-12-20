namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Trainer-only evaluation data for a session.</summary>
public sealed class SessionEvaluationsHttpResponse
{
    /// <summary>Attendees by occurrence.</summary>
    public required IReadOnlyList<ParticipantEvaluationHttpResponse> Entries { get; init; }
}
