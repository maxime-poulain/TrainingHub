namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>A member with a retained enrollment.</summary>
public sealed class EnrolledParticipantDto
{
    /// <summary>Account identifier.</summary>
    public required Guid ParticipantId { get; init; }

    /// <summary>Current first name.</summary>
    public required string Firstname { get; init; }

    /// <summary>Current last name.</summary>
    public required string Lastname { get; init; }
}
