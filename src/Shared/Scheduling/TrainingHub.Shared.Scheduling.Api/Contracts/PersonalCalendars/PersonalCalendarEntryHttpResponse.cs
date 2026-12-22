namespace TrainingHub.Shared.Scheduling.Api.Contracts.PersonalCalendars;

/// <summary>One commitment of the signed-in member.</summary>
public sealed class PersonalCalendarEntryHttpResponse
{
    /// <summary>The session behind the appointment.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence, stable across reschedules.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>The caller’s enrollment when attending.</summary>
    public required Guid? EnrollmentId { get; init; }

    /// <summary>Current catalog title, falling back to the title agreed at enrollment.</summary>
    public required string? TrainingTitle { get; init; }

    /// <summary>Participant or Trainer.</summary>
    public required string Role { get; init; }

    /// <summary>Seat held on this date, for attendance only.</summary>
    public required string? Seat { get; init; }

    /// <summary>Delivery mode.</summary>
    public required string? Mode { get; init; }

    /// <summary>City of onsite teaching, never a private address.</summary>
    public required string? City { get; init; }

    /// <summary>Whether a replacement teaches this occurrence.</summary>
    public required bool IsReplacement { get; init; }

    /// <summary>Current start, absent while awaiting a new date.</summary>
    public required DateTimeOffset? StartsAt { get; init; }

    /// <summary>Current end, absent while awaiting a new date.</summary>
    public required DateTimeOffset? EndsAt { get; init; }

    /// <summary>Another commitment overlaps this appointment, including on another page.</summary>
    public required bool Overlaps { get; init; }

    /// <summary>
    /// Less than an hour separates this class from the commitment before or after it, held at another
    /// address. Neither address is named.
    /// </summary>
    public required bool ShortTrip { get; init; }

    /// <summary>Whether the caller misses it during a break. It stays a commitment, since the seat is kept.</summary>
    public required bool OnBreak { get; init; }

    /// <summary>Whether the caller attends this one class to make up for one they missed in their own session.</summary>
    public required bool IsMakeUp { get; init; }
}
