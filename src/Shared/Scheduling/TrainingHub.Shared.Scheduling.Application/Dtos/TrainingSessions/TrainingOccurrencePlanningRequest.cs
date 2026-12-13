namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What the layered application service accepts to plan an occurrence of a training session.
/// </summary>
/// <remarks>
/// A day and two times of day, read in Brussels local time: that is how a trainer says when a
/// training takes place, and the domain is what turns the three into instants and refuses a time
/// the clocks skip or repeat.
/// </remarks>
public sealed class TrainingOccurrencePlanningRequest
{
    /// <summary>
    /// The day the occurrence takes place, in Brussels.
    /// </summary>
    public DateOnly Day { get; init; }

    /// <summary>
    /// The time of day the occurrence starts, in Brussels.
    /// </summary>
    public TimeOnly StartsAt { get; init; }

    /// <summary>
    /// The time of day the occurrence ends, in Brussels.
    /// </summary>
    public TimeOnly EndsAt { get; init; }
}
