namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>The practical needs the caller shares for one session.</summary>
public sealed class OwnAccommodationsHttpResponse
{
    /// <summary>What they asked for, by name.</summary>
    public required List<string> Needs { get; init; }

    /// <summary>When they agreed to share it.</summary>
    public required DateTimeOffset ConsentedAt { get; init; }
}
