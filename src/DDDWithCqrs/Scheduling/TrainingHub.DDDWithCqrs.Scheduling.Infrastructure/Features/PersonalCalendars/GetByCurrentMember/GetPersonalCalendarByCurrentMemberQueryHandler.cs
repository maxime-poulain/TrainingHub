using TrainingHub.Shared;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.PersonalCalendars.GetByCurrentMember;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.PersonalCalendars.GetByCurrentMember;

/// <summary>Only confirmed attendance and assigned teaching are appointments.</summary>
public sealed class GetPersonalCalendarByCurrentMemberQueryHandler(IPersonalCalendarQuery calendar, ICurrentUserService caller)
    : IQueryHandler<GetPersonalCalendarByCurrentMemberQuery, PagedResult<PersonalCalendarEntryDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<PersonalCalendarEntryDto>> Handle(
        GetPersonalCalendarByCurrentMemberQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await calendar.GetAsync(caller, request.Paging, cancellationToken);
    }
}
