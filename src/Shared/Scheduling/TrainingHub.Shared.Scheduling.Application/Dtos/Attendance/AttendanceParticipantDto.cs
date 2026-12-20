namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>A participant with at least one recorded attendance mark.</summary>
public sealed class AttendanceParticipantDto
{
    /// <summary>The participant's account, shared by all their enrollments.</summary>
    public required Guid ParticipantId { get; init; }

    /// <summary>The participant's first name.</summary>
    public required string Firstname { get; init; }

    /// <summary>The participant's last name.</summary>
    public required string Lastname { get; init; }

    /// <summary>The address that distinguishes namesakes.</summary>
    public required string Email { get; init; }
}
