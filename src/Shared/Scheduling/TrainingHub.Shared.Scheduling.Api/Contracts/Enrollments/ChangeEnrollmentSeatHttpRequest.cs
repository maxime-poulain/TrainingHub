using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// The body of <c>PUT /Enrollment/{enrollmentId}/occurrences/{trainingOccurrenceId}/seat</c>.
/// </summary>
/// <remarks>
/// The seat the caller wants for that occurrence, and any travel acknowledgment: the enrollment and the
/// occurrence are the route's, the participant is the caller, and the other occurrences keep the
/// seat they have (ADR 0142).
/// </remarks>
public sealed class ChangeEnrollmentSeatHttpRequest
{
    /// <summary>
    /// The kind of seat asked for: <c>Onsite</c> or <c>Remote</c>, among those the session offers.
    /// </summary>
    [Required]
    public string Seat { get; init; } = null!;

    /// <summary>Echo the private reference only after accepting the displayed travel warning.</summary>
    public string? TravelAcknowledgment { get; init; }
}
