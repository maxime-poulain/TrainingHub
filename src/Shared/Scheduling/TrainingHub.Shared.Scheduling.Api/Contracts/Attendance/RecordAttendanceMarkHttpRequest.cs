using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;

/// <summary>
/// The body of <c>PUT /Attendance/{trainingSessionId}/occurrences/{trainingOccurrenceId}/marks/{enrollmentId}</c>.
/// </summary>
/// <remarks>
/// The mark and nothing else: the session, the occurrence and the participant are the route's, and
/// the trainer is the caller (ADR 0145).
/// </remarks>
public sealed class RecordAttendanceMarkHttpRequest
{
    /// <summary>The mark: <c>Present</c>, <c>Late</c> or <c>Absent</c>.</summary>
    [Required]
    public string Mark { get; init; } = null!;
}
