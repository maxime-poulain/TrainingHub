namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// An occurrence called off after its participant enrolled. The session goes on with its other
/// occurrences (ADR 0194).
/// </summary>
public sealed class EnrollmentCanceledOccurrenceHttpResponse
{
    /// <summary>The occurrence.</summary>
    public required Guid Id { get; init; }

    /// <summary>When it was to start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it was to end.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>
    /// Why: <c>TrainerUnavailable</c>, <c>VenueUnavailable</c>, <c>InsufficientDemand</c> or <c>Other</c>.
    /// </summary>
    public required string Cause { get; init; }

    /// <summary>The instant it was called off.</summary>
    public required DateTimeOffset CanceledAt { get; init; }
}
