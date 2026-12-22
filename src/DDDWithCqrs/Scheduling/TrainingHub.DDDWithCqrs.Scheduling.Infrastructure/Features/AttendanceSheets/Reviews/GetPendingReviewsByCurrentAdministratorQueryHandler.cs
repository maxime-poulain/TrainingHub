using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.AttendanceSheets.Reviews;

/// <summary>Page the actionable requests before looking up names.</summary>
public sealed class GetPendingReviewsByCurrentAdministratorQueryHandler(
    SchedulingDbContext context, IAccountNameStore accounts, TimeProvider clock, ICurrentUserService caller)
    : IQueryHandler<GetPendingReviewsByCurrentAdministratorQuery, PagedResult<PendingReviewDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<PendingReviewDto>> Handle(GetPendingReviewsByCurrentAdministratorQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!caller.CanActForCenter)
        {
            return new PagedResult<PendingReviewDto>([], request.Paging.Page, request.Paging.PageSize, 0);
        }

        return await context.GetPendingReviewsAsync(clock.GetUtcNow(), cancellationToken)
            .PendingReviewsAsync(request.Paging, accounts, cancellationToken);
    }
}
