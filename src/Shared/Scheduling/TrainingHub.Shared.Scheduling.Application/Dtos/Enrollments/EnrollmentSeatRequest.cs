namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// What the layered application service accepts to change the seat the caller holds for one
/// occurrence (ADR 0142).
/// </summary>
/// <remarks>
/// The seat and any travel acknowledgment: the enrollment and the occurrence are named beside it, and the participant is
/// the caller.
/// </remarks>
public sealed class EnrollmentSeatRequest
{
    /// <summary>The kind of seat asked for: <c>Onsite</c> or <c>Remote</c>.</summary>
    public string Seat { get; init; } = null!;

    /// <summary>Echo the private reference only after accepting the displayed travel warning.</summary>
    public string? TravelAcknowledgment { get; init; }
}
