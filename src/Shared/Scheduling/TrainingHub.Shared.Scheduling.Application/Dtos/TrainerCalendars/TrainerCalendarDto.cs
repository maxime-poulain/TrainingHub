namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;

/// <summary>One trainer's private calendar, as read before an edit.</summary>
public sealed record TrainerCalendarDto(
    List<UnavailabilityDto> Unavailabilities,
    List<CalendarConflictDto> OccurrencesToReschedule,
    byte[] RowVersion);

/// <summary>One declaration, including the identity used to revise it.</summary>
public sealed record UnavailabilityDto(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt);

/// <summary>A commitment to reschedule through its session.</summary>
public sealed record CalendarConflictDto(
    Guid TrainingSessionId, Guid TrainingOccurrenceId, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
