namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>An absence declaration without reasons or attachments.</summary>
public sealed class ReportAbsenceHttpRequest
{
    /// <summary>Whether to request justification from the administration.</summary>
    public required bool RequestJustification { get; init; }
}
