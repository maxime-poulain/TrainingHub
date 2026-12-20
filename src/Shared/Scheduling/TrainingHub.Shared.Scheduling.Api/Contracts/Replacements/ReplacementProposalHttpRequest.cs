using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using TrainingHub.Shared.Api.Contracts;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>Occurrence-level replacement details.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ReplacementProposalHttpRequest
{
    /// <summary>TrainingSessionId.</summary>
    [NotEmptyIdentifier]
    public Guid TrainingSessionId { get; init; }

    /// <summary>CandidateId.</summary>
    [NotEmptyIdentifier]
    public Guid? CandidateId { get; init; }

    /// <summary>The proposer confirms this colleague can teach the selected classes.</summary>
    public bool QualificationConfirmed { get; init; }

    /// <summary>OccurrenceIds.</summary>
    [Required, MinLength(1)]
    public required List<Guid> OccurrenceIds { get; init; }

    /// <summary>Day.</summary>
    public DateOnly? Day { get; init; }

    /// <summary>StartsAt.</summary>
    public TimeOnly? StartsAt { get; init; }

    /// <summary>EndsAt.</summary>
    public TimeOnly? EndsAt { get; init; }
}
