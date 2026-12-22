namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>A participant on break for the day of an attendance sheet.</summary>
public sealed class ParticipantOnBreakHttpResponse
{
    /// <summary>The enrollment, which keeps its seat.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The first name, or <see langword="null"/> when the account has none.</summary>
    public string? Firstname { get; init; }

    /// <summary>The last name, or <see langword="null"/> when the account has none.</summary>
    public string? Lastname { get; init; }
}
