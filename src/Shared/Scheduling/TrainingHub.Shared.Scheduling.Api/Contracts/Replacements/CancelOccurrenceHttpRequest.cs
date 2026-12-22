using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>
/// Calls off one class for good while its session goes on. To keep the class and look for another
/// date, postpone it instead.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CancelOccurrenceHttpRequest
{
    /// <summary>The published session.</summary>
    [NotEmptyIdentifier]
    public Guid TrainingSessionId { get; init; }

    /// <summary>The class to call off.</summary>
    [NotEmptyIdentifier]
    public Guid OccurrenceId { get; init; }

    /// <summary>The start shown when the organizer confirmed the cancellation.</summary>
    public required DateTimeOffset ExpectedStart { get; init; }

    /// <summary>
    /// Why: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c>, <c>InsufficientDemand</c> or
    /// <c>Other</c>. Participants are told this, never the note.
    /// </summary>
    [Required]
    public string Cause { get; init; } = null!;

    /// <summary>What the organizer wants to add, at most 500 characters. Confidential.</summary>
    public string? Note { get; init; }
}
