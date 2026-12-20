using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Exclude a participant from a session in progress.</summary>
public sealed class ExcludeEnrollmentHttpRequest
{
    /// <summary>The selected grounds, distinct from a reprimand's severity.</summary>
    [Required]
    public string Motive { get; init; } = null!;

    /// <summary>The explanation communicated in person.</summary>
    [Required]
    public string? Explanation { get; init; }
}
