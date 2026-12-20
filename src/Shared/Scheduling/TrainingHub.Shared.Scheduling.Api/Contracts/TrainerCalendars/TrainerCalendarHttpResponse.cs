namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;

/// <summary>The caller's declarations and outstanding scheduling conflicts.</summary>
public sealed class TrainerCalendarHttpResponse
{
    /// <summary>The trainer's own declarations in chronological order.</summary>
    public required List<UnavailabilityHttpResponse> Unavailabilities { get; init; }

    /// <summary>Every affected occurrence once, in chronological order.</summary>
    public required List<CalendarConflictHttpResponse> OccurrencesToReschedule { get; init; }
}
