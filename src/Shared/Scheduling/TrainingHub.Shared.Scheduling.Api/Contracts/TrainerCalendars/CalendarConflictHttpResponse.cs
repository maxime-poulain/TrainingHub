namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;

/// <summary>One occurrence overlapping a private interval.</summary>
public sealed class CalendarConflictHttpResponse
{
    /// <summary>The session in which to move this occurrence.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence to move.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The first instant.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The exclusive end.</summary>
    public required DateTimeOffset EndsAt { get; init; }
}
