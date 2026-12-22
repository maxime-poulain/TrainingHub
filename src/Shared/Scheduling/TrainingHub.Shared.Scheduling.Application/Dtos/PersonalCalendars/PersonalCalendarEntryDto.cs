namespace TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

/// <summary>One commitment of the signed-in member.</summary>
public sealed record PersonalCalendarEntryDto(
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid? EnrollmentId,
    string? TrainingTitle,
    string Role,
    string? Seat,
    string? Mode,
    string? City,
    bool IsReplacement,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool Overlaps,
    bool ShortTrip,
    bool OnBreak = false,
    bool IsMakeUp = false);
