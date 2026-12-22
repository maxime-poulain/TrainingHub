using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Absences;

/// <summary>Page the actionable requests before looking up names.</summary>
public sealed class GetPendingAbsencesByCurrentAdministratorQueryHandler(
    SchedulingDbContext context, IAccountNameStore accounts, TimeProvider clock, ICurrentUserService caller)
    : IQueryHandler<GetPendingAbsencesByCurrentAdministratorQuery, PagedResult<AbsenceReportDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<AbsenceReportDto>> Handle(GetPendingAbsencesByCurrentAdministratorQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!caller.CanActForCenter)
        {
            return new PagedResult<AbsenceReportDto>([], request.Paging.Page, request.Paging.PageSize, 0);
        }

        return await context.GetPendingAbsencesAsync(clock.GetUtcNow(), cancellationToken)
            .PendingAsync(request.Paging, accounts, cancellationToken);
    }
}
