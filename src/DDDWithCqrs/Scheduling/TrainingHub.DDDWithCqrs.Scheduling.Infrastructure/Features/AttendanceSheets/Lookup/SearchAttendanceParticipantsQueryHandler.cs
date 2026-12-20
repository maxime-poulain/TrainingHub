using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Lookup;

/// <summary>Matches namesakes against recorded attendance directly in Scheduling.</summary>
public sealed class SearchAttendanceParticipantsQueryHandler(
    SchedulingDbContext schedulingDbContext,
    IAccountSearch accounts,
    TimeProvider timeProvider)
    : IQueryHandler<SearchAttendanceParticipantsQuery, PagedResult<AttendanceParticipantDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<AttendanceParticipantDto>> Handle(
        SearchAttendanceParticipantsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await AttendanceLookupProjections.SearchParticipantsAsync(
            request.Firstname, request.Lastname, request.Paging, accounts, timeProvider.GetUtcNow(),
            schedulingDbContext.GetRecordedAsync,
            cancellationToken);
    }
}
