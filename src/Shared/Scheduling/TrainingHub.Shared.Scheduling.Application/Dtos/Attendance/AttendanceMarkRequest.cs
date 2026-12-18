namespace TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

/// <summary>
/// The mark a trainer takes for one participant, as the layered application accepts it.
/// </summary>
public sealed class AttendanceMarkRequest
{
    /// <summary>The mark: <c>Present</c>, <c>Late</c> or <c>Absent</c>.</summary>
    public string Mark { get; init; } = null!;
}
