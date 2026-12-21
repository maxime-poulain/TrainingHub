namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>One occurrence the participant attended, with no assertion about duration.</summary>
public sealed class AttestedOccurrenceHttpResponse
{
    /// <summary>Scheduled start of the occurrence.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The current recorded mark, Present or Late.</summary>
    public required string Mark { get; init; }
}
