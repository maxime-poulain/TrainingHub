using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>Names a class the session's trainer is to teach after all, at the time they were shown.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class OwnClassHttpRequest
{
    /// <summary>The published session.</summary>
    [NotEmptyIdentifier]
    public Guid TrainingSessionId { get; init; }

    /// <summary>The class.</summary>
    [NotEmptyIdentifier]
    public Guid OccurrenceId { get; init; }

    /// <summary>The start shown when the organizer confirmed. A class that moved since is not changed.</summary>
    public required DateTimeOffset ExpectedStart { get; init; }
}
