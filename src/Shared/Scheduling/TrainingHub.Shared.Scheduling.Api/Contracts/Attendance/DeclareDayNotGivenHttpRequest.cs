using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>
/// The body of <c>POST /Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/not-given</c>.
/// </summary>
/// <remarks>
/// Why the day was not given, and what the trainer wants to add (ADR 0145).
/// </remarks>
public sealed class DeclareDayNotGivenHttpRequest
{
    /// <summary>Why: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c> or <c>Other</c>.</summary>
    [Required]
    public string Cause { get; init; } = null!;

    /// <summary>What the trainer wants to add, at most 500 characters. Confidential.</summary>
    public string? Note { get; init; }
}
