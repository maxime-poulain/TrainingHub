using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Lookup;

/// <summary>Read only the occurrence, its timing and its original outcome.</summary>
public sealed class GetTeachingTimesByDayQueryHandler(SchedulingDbContext schedulingDbContext, ITrainingTitleQuery trainingTitles)
    : IQueryHandler<GetTeachingTimesByDayQuery, PagedResult<TeachingTimeDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<TeachingTimeDto>> Handle(
        GetTeachingTimesByDayQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await schedulingDbContext.GetTeachingAsync(request.Day, cancellationToken)
            .ToTeachingTimesAsync(request.Paging, trainingTitles, cancellationToken);
    }
}
