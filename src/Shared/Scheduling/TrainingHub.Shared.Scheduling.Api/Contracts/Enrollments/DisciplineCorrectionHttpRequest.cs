using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Correct an exclusion as an administrator.</summary>
public sealed class DisciplineCorrectionHttpRequest
{
    /// <summary>Facts supporting the decision.</summary>
    [Required]
    public string Justification { get; init; } = null!;
}
