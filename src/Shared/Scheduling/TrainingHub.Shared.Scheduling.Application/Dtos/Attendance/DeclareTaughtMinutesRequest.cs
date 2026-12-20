namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>Declare how many minutes of an interrupted occurrence were taught.</summary>
public sealed class DeclareTaughtMinutesRequest
{
    /// <summary>Minutes of instruction excluding breaks.</summary>
    public required int Minutes { get; init; }
}
