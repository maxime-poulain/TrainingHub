using TrainingHub.Shared;
using TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.PersonalCalendars.GetByCurrentMember;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>Exercise personal calendars through the query handler.</summary>
public sealed class GetPersonalCalendarByCurrentMemberQueryHandlerTests : PersonalCalendarQueryTests
{
    /// <inheritdoc />
    protected override Task<PagedResult<PersonalCalendarEntryDto>> ReadAsync(PersonalCalendarQuery query, ICurrentUserService caller, PageRequest paging)
        => new GetPersonalCalendarByCurrentMemberQueryHandler(query, caller).Handle(new(paging), CancellationToken.None).AsTask();
}
