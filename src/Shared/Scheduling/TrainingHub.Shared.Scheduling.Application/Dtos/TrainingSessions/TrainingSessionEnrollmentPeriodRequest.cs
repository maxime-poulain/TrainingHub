namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// What the layered application service accepts to say when a training session can be enrolled in.
/// </summary>
/// <remarks>
/// Two days and two times of day, read in Brussels local time, the way an occurrence is planned:
/// the domain turns them into instants and refuses a time the clocks skip or repeat.
/// </remarks>
public sealed class TrainingSessionEnrollmentPeriodRequest
{
    /// <summary>
    /// The day enrollment opens, in Brussels.
    /// </summary>
    public DateOnly OpensOn { get; init; }

    /// <summary>
    /// The time of day enrollment opens, in Brussels.
    /// </summary>
    public TimeOnly OpensAt { get; init; }

    /// <summary>
    /// The day enrollment closes, in Brussels.
    /// </summary>
    public DateOnly ClosesOn { get; init; }

    /// <summary>
    /// The time of day enrollment closes, in Brussels.
    /// </summary>
    public TimeOnly ClosesAt { get; init; }
}
