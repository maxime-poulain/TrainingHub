using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;

/// <summary>The administrative review queue.</summary>
public sealed class GetPendingAbsencesByCurrentAdministratorQuery : IQuery<PagedResult<AbsenceReportDto>>
{
    /// <summary>Page to return.</summary>
    public PageRequest Paging { get; init; } = new();
}
