namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>A matching participant with recorded attendance.</summary>
public sealed class AttendanceParticipantHttpResponse
{
    /// <summary>Account identifier for the selected participant.</summary>
    public required Guid ParticipantId { get; init; }

    /// <summary>First name on the account.</summary>
    public required string Firstname { get; init; }

    /// <summary>Last name on the account.</summary>
    public required string Lastname { get; init; }

    /// <summary>Account email to distinguish people sharing a name.</summary>
    public required string Email { get; init; }
}
