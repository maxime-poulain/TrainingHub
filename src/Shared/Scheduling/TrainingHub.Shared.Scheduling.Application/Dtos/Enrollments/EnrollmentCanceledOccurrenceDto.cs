namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// An occurrence called off after its participant enrolled, without the organizer's note (ADR 0194).
/// </summary>
public sealed record EnrollmentCanceledOccurrenceDto
{
    /// <summary>The occurrence.</summary>
    public required Guid Id { get; init; }

    /// <summary>When it was to start.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it was to end.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>Why it was called off.</summary>
    public required string Cause { get; init; }

    /// <summary>When it was called off.</summary>
    public required DateTimeOffset CanceledAt { get; init; }
}
