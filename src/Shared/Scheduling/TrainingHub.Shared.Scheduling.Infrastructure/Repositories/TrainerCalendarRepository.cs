using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes trainer calendars through EF Core.
/// </summary>
public sealed class TrainerCalendarRepository(SchedulingDbContext schedulingDbContext) : ITrainerCalendarRepository
{
    /// <inheritdoc />
    public async Task<TrainerCalendar?> ReadByTrainerIdAsync(
        TrainerId trainerId,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.TrainerCalendars.AsNoTracking()
            .FirstOrDefaultAsync(calendar => calendar.Id == trainerId, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<TrainerCalendar?> GetByTrainerIdAsync(
        TrainerId trainerId,
        CancellationToken cancellationToken = default)
    {
        return await schedulingDbContext.TrainerCalendars
            .FirstOrDefaultAsync(calendar => calendar.Id == trainerId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Registers a new calendar to be written when the unit of work commits.
    /// </summary>
    public void Add(TrainerCalendar trainerCalendar)
    {
        schedulingDbContext.TrainerCalendars.Add(trainerCalendar);
    }

    /// <summary>
    /// Marks a calendar as changed.
    /// </summary>
    public void Update(TrainerCalendar trainerCalendar)
    {
        schedulingDbContext.MarkRootAsChanged(trainerCalendar);
    }
}
