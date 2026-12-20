using TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Only the trainer's private endpoint exposes these intervals.</summary>
public static class TrainerCalendarMappings
{
    /// <summary>Leaves the version for the ETag header.</summary>
    public static TrainerCalendarHttpResponse ToHttp(this TrainerCalendarDto calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);

        return new TrainerCalendarHttpResponse
        {
            Unavailabilities = calendar.Unavailabilities.ConvertAll(interval => new UnavailabilityHttpResponse
            {
                Id = interval.Id,
                StartsAt = interval.StartsAt,
                EndsAt = interval.EndsAt
            }),
            OccurrencesToReschedule = calendar.OccurrencesToReschedule.ConvertAll(item => new CalendarConflictHttpResponse
            {
                TrainingSessionId = item.TrainingSessionId,
                TrainingOccurrenceId = item.TrainingOccurrenceId,
                StartsAt = item.StartsAt,
                EndsAt = item.EndsAt
            })
        };
    }
}
