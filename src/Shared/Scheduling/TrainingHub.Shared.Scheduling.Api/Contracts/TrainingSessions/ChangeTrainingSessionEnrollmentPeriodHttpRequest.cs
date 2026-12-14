using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The body of <c>PUT /TrainingSession/{trainingSessionId}/enrollment-period</c>.
/// </summary>
/// <remarks>
/// Two days and two times of day, read in Brussels local time, the way an occurrence is planned.
/// The four are nullable so that a missing one is refused by <c>[Required]</c> rather than
/// silently read as midnight on the first day of year one.
/// </remarks>
public sealed class ChangeTrainingSessionEnrollmentPeriodHttpRequest
{
    /// <summary>The day enrollment opens, in Brussels.</summary>
    [Required]
    public DateOnly? OpensOn { get; init; }

    /// <summary>The time of day enrollment opens, in Brussels.</summary>
    [Required]
    public TimeOnly? OpensAt { get; init; }

    /// <summary>The day enrollment closes, in Brussels.</summary>
    [Required]
    public DateOnly? ClosesOn { get; init; }

    /// <summary>The time of day enrollment closes, in Brussels.</summary>
    [Required]
    public TimeOnly? ClosesAt { get; init; }
}
