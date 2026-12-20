using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;

/// <summary>A private interval in Brussels time. No explanation or supporting document is accepted.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UnavailabilityHttpRequest
{
    /// <summary>The day the interval begins.</summary>
    [Required]
    public DateOnly? StartDay { get; init; }

    /// <summary>The local start time.</summary>
    [Required]
    public TimeOnly? StartsAt { get; init; }

    /// <summary>The day the interval ends.</summary>
    [Required]
    public DateOnly? EndDay { get; init; }

    /// <summary>The exclusive local end time.</summary>
    [Required]
    public TimeOnly? EndsAt { get; init; }
}
