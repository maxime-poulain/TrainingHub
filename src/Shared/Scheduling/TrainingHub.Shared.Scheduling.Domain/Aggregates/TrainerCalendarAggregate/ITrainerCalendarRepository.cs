namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

/// <summary>
/// Reads and stages the calendar of a trainer, commitments included.
/// </summary>
/// <remarks>
/// The two writing methods only stage a change; nothing reaches the store until the use case
/// commits through <see cref="ISchedulingUnitOfWork"/>. A calendar is never removed: one whose
/// commitments have all ended is an empty calendar, and the next reservation finds it.
/// </remarks>
public interface ITrainerCalendarRepository
{
    /// <summary>
    /// Finds the calendar of a trainer, or <see langword="null"/> when that trainer was never
    /// committed to anything.
    /// </summary>
    /// <param name="trainerId">The account of the trainer.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The calendar, or <see langword="null"/>.</returns>
    Task<TrainerCalendar?> GetByTrainerIdAsync(UserId trainerId, CancellationToken cancellationToken = default);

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
