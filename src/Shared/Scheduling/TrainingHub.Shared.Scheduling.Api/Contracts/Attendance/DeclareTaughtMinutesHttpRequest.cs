namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>Declare how many minutes of an interrupted occurrence were taught.</summary>
public sealed class DeclareTaughtMinutesHttpRequest
{
    /// <summary>Minutes of instruction excluding breaks.</summary>
    public required int Minutes { get; init; }
}
