namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Correct the teaching time for a disputed occurrence.</summary>
public sealed class CorrectTaughtMinutesHttpRequest
{
    /// <summary>Minutes of instruction excluding breaks.</summary>
    public required int Minutes { get; init; }

    /// <summary>Previously reviewed value, or null for an uncorrected presumption.</summary>
    public int? ExpectedMinutes { get; init; }

    /// <summary>Confidential reason for the administrative correction.</summary>
    public required string Reason { get; init; }
}
