namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What the layered stack's application service accepts to reschedule an occurrence.
/// </summary>
/// <remarks>
/// The new schedule is a day and two times of day in Brussels, as when the occurrence was planned.
/// </remarks>
public sealed class TrainingOccurrenceRescheduleRequest
{
    /// <summary>
    /// The day the occurrence moves to, in Brussels.
    /// </summary>
    public DateOnly Day { get; init; }

    /// <summary>
    /// The time of day it starts, in Brussels.
    /// </summary>
    public TimeOnly StartsAt { get; init; }

    /// <summary>
    /// The time of day it ends, in Brussels.
    /// </summary>
    public TimeOnly EndsAt { get; init; }

    /// <summary>
    /// Why it moves: <c>Planned</c>, at least 48 hours ahead, or <c>Unforeseen</c>.
    /// </summary>
    public string Reason { get; init; } = null!;

    /// <summary>
    /// What the trainer wants to add, if anything. Confidential.
    /// </summary>
    public string? Note { get; init; }
}
