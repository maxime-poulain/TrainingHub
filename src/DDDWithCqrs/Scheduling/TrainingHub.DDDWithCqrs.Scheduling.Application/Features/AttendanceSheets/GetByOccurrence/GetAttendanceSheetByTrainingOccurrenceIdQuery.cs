using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetByOccurrence;

/// <summary>
/// Reads the attendance sheet of one occurrence of a session, and only if the caller is its trainer
/// (ADR 0145).
/// </summary>
public sealed class GetAttendanceSheetByTrainingOccurrenceIdQuery : IQuery<AttendanceSheetDto?>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }
}
