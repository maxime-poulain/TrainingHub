using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;

/// <summary>List occurrences whose teaching time is open to review, regardless of recorded marks.</summary>
public sealed class GetTeachingTimesByDayQuery : IQuery<PagedResult<TeachingTimeDto>>
{
    /// <summary>Local calendar day in Brussels.</summary>
    public required DateOnly Day { get; init; }

    /// <summary>Page of matching occurrences.</summary>
    public PageRequest Paging { get; init; } = new();
}
