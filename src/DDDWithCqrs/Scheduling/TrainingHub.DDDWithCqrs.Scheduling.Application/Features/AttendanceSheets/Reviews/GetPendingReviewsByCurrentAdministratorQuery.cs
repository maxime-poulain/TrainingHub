using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;

/// <summary>The administrative review queue.</summary>
public sealed class GetPendingReviewsByCurrentAdministratorQuery : IQuery<PagedResult<PendingReviewDto>>
{
    /// <summary>Page to return.</summary>
    public PageRequest Paging { get; init; } = new();
}
