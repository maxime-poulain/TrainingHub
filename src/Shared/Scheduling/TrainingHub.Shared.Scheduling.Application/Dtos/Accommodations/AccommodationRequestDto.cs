namespace TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;

/// <summary>
/// What one participant asked to have arranged, for the classes the reader must act on.
/// </summary>
/// <remarks>
/// Read by the responsible trainer, by a replacement for their own classes and by the
/// administration, and by nobody else (ENR-87, ADR 0202).
/// </remarks>
/// <param name="EnrollmentId">The enrollment.</param>
/// <param name="Firstname">The participant's first name, if known.</param>
/// <param name="Lastname">The participant's last name, if known.</param>
/// <param name="Needs">What to arrange, by name.</param>
/// <param name="RequestedAt">When the participant agreed to share it.</param>
/// <param name="Classes">The classes it is for, earliest first, among those the reader answers for.</param>
public sealed record AccommodationRequestDto(
    Guid EnrollmentId,
    string? Firstname,
    string? Lastname,
    IReadOnlyList<string> Needs,
    DateTimeOffset RequestedAt,
    IReadOnlyList<AccommodatedOccurrenceDto> Classes);
