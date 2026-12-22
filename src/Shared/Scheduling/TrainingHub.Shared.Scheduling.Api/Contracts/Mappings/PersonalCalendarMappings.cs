using TrainingHub.Shared.Scheduling.Api.Contracts.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;

/// <summary>Expose only the member’s own commitments.</summary>
public static class PersonalCalendarMappings
{
    /// <summary>Map one page of appointments.</summary>
    public static List<PersonalCalendarEntryHttpResponse> ToHttp(this IEnumerable<PersonalCalendarEntryDto> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return [.. entries.Select(entry => new PersonalCalendarEntryHttpResponse
        {
            TrainingSessionId = entry.TrainingSessionId,
            TrainingOccurrenceId = entry.TrainingOccurrenceId,
            EnrollmentId = entry.EnrollmentId,
            TrainingTitle = entry.TrainingTitle,
            Role = entry.Role,
            Seat = entry.Seat,
            Mode = entry.Mode,
            City = entry.City,
            IsReplacement = entry.IsReplacement,
            StartsAt = entry.StartsAt,
            EndsAt = entry.EndsAt,
            Overlaps = entry.Overlaps,
            ShortTrip = entry.ShortTrip,
            OnBreak = entry.OnBreak,
            IsMakeUp = entry.IsMakeUp
        })];
    }
}
