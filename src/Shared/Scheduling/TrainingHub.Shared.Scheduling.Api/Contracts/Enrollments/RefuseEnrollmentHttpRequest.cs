using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>A trainer's confidential reason for refusing an enrollment.</summary>
public sealed class RefuseEnrollmentHttpRequest
{
    /// <summary>A conduct motive from the closed list.</summary>
    [Required]
    public string Motive { get; init; } = null!;

    /// <summary>One to 500 characters for Other only.</summary>
    public string? Explanation { get; init; }
}
