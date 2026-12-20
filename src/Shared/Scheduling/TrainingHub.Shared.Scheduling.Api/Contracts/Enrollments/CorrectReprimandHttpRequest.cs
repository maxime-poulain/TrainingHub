using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>Correct a reprimand as an administrator.</summary>
public sealed class CorrectReprimandHttpRequest
{
    /// <summary>Position in the retained reprimand history.</summary>
    public required int Index { get; init; }

    /// <summary>Facts supporting the decision.</summary>
    [Required]
    public string Justification { get; init; } = null!;
}
