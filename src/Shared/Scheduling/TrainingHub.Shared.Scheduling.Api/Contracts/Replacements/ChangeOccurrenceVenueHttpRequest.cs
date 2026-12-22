using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>
/// Holds one class of a published session in another place. Its date, the other classes and the
/// remote room stay as they are.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ChangeOccurrenceVenueHttpRequest
{
    /// <summary>The published session.</summary>
    [NotEmptyIdentifier]
    public Guid TrainingSessionId { get; init; }

    /// <summary>The class that moves.</summary>
    [NotEmptyIdentifier]
    public Guid OccurrenceId { get; init; }

    /// <summary>The start shown when the organizer confirmed the move.</summary>
    public required DateTimeOffset ExpectedStart { get; init; }

    /// <summary>The place the class moves to.</summary>
    [Required]
    public TrainingSessionPlaceHttpRequest Place { get; init; } = null!;

    /// <summary>The seats of its room, at least those already held in the room for this class.</summary>
    public required int OnsiteCapacity { get; init; }

    /// <summary>Why, in at most 500 characters. Confidential: participants are told the place alone.</summary>
    [Required]
    public string Reason { get; init; } = null!;
}
