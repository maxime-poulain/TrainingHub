using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Record a reprimand without ending the enrollment.</summary>
public sealed class RecordReprimandHttpRequest
{
    /// <summary>Minor or serious.</summary>
    [Required]
    public string Severity { get; init; } = null!;

    /// <summary>Facts supporting the decision.</summary>
    [Required]
    public string Justification { get; init; } = null!;
}
