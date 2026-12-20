using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>Confirm that a specific appointment cannot take place. Its new date is unknown.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PostponeOccurrenceHttpRequest
{
    /// <summary>The published session.</summary>
    [NotEmptyIdentifier]
    public Guid TrainingSessionId { get; init; }

    /// <summary>The affected class.</summary>
    [NotEmptyIdentifier]
    public Guid OccurrenceId { get; init; }

    /// <summary>The start shown when the organizer confirmed the postponement.</summary>
    public required DateTimeOffset ExpectedStart { get; init; }
}
