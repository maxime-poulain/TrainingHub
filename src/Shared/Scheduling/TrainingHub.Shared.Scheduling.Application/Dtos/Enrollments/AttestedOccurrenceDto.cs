namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>One occurrence the participant attended, with verified minutes when available.</summary>
public sealed class AttestedOccurrenceDto
{
    /// <summary>Scheduled start of the occurrence.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The current recorded mark, Present or Late.</summary>
    public required string Mark { get; init; }

    /// <summary>Verified minutes from complete evidence only. Null when none are known.</summary>
    public int? AttendedMinutes { get; init; }
}
