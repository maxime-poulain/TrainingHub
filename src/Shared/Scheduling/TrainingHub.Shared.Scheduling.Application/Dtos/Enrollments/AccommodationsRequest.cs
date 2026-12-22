namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// The practical needs a participant chose to share for a session.
/// </summary>
public sealed class AccommodationsRequest
{
    /// <summary>The names of the needs chosen.</summary>
    public required IReadOnlyCollection<string> Needs { get; init; }

    /// <summary>Whether the participant agreed to share them.</summary>
    public required bool Consent { get; init; }
}
