using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Record a meeting, signature or refusal.</summary>
public sealed class ExclusionDocumentHttpRequest
{
    /// <summary>Meeting mode, signature method or refusal.</summary>
    [Required]
    public string Action { get; init; } = null!;
}
