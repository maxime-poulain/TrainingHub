namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>A participant the attendance sheet names without expecting them (ADR 0199).</summary>
/// <param name="EnrollmentId">The enrollment.</param>
/// <param name="Firstname">The first name the account states, or <see langword="null"/>.</param>
/// <param name="Lastname">The last name the account states, or <see langword="null"/>.</param>
public sealed record ParticipantOnBreakDto(Guid EnrollmentId, string? Firstname, string? Lastname);
