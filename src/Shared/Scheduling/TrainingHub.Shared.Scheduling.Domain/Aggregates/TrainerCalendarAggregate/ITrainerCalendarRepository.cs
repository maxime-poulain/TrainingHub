namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

/// <summary>
/// Reads and stages the calendar of a trainer, commitments included.
/// </summary>
/// <remarks>
/// The writing methods only stage a change; nothing reaches the store until the use case
/// commits through <see cref="ISchedulingUnitOfWork"/>. A calendar is never removed: one whose
/// commitments have all ended is an empty calendar, and the next reservation finds it.
/// </remarks>
public interface ITrainerCalendarRepository
{
    /// <summary>Reads the trainer's calendar without tracking it for a change.</summary>
    Task<TrainerCalendar?> ReadByTrainerIdAsync(TrainerId trainerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the calendar of a trainer, or <see langword="null"/> before the trainer first
    /// reserves a slot or declares unavailability.
    /// </summary>
    /// <param name="trainerId">The trainer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The calendar, or <see langword="null"/>.</returns>
    Task<TrainerCalendar?> GetByTrainerIdAsync(TrainerId trainerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new calendar to be written when the unit of work commits.
    /// </summary>
    /// <param name="trainerCalendar">The calendar.</param>
    void Add(TrainerCalendar trainerCalendar);

    /// <summary>
    /// Stages the changes made to a calendar that was read through this repository.
    /// </summary>
    /// <param name="trainerCalendar">The calendar.</param>
    void Update(TrainerCalendar trainerCalendar);
}
