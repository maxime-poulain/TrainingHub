namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>
/// The declaration that an occurrence was not given, as the layered application accepts it.
/// </summary>
public sealed class OccurrenceNotGivenRequest
{
    /// <summary>Why: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c> or <c>Other</c>.</summary>
    public string Cause { get; init; } = null!;

    /// <summary>What the trainer wants to add, or <see langword="null"/>.</summary>
    public string? Note { get; init; }
}
