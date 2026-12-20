using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>Occurrence-level replacement details.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ReplacementAnswerHttpRequest
{
    /// <summary>TrainingSessionId.</summary>
    [NotEmptyIdentifier]
    public Guid TrainingSessionId { get; init; }

    /// <summary>InvitationId.</summary>
    [NotEmptyIdentifier]
    public Guid InvitationId { get; init; }

    /// <summary>Accept.</summary>
    [Required]
    public bool? Accept { get; init; }
}
