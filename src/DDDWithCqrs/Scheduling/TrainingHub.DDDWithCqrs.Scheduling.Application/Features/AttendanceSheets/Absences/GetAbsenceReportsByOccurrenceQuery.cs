using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;

/// <summary>Read the current declarations for an assigned occurrence.</summary>
public sealed class GetAbsenceReportsByOccurrenceQuery : IQuery<PagedResult<AbsenceReportDto>?>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The occurrence.</summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>Page of declarations requested.</summary>
    public PageRequest Paging { get; init; } = new();
}
