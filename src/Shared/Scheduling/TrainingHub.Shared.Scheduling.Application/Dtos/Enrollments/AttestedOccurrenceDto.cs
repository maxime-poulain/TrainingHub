namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>One occurrence the participant attended, with no assertion about duration.</summary>
public sealed class AttestedOccurrenceDto
{
    /// <summary>Scheduled start of the occurrence.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The current recorded mark, Present or Late.</summary>
    public required string Mark { get; init; }
}
