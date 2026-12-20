using System.ComponentModel.DataAnnotations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>The trainer's starting date and times, total count and repetition pattern.</summary>
public sealed class OccurrencePreviewHttpRequest
{
    /// <summary>The first date to consider in Brussels.</summary>
    [Required]
    public DateOnly? Day { get; init; }

    /// <summary>The local start time.</summary>
    [Required]
    public TimeOnly? StartsAt { get; init; }

    /// <summary>The local end time, including midnight.</summary>
    [Required]
    public TimeOnly? EndsAt { get; init; }

    /// <summary>The total number of occurrences, including the first.</summary>
    [Required, Range(1, OccurrenceRepetition.MaximumCount)]
    public int? Count { get; init; }

    /// <summary>Consecutive or Weekly.</summary>
    [Required]
    public string Pattern { get; init; } = string.Empty;
}
