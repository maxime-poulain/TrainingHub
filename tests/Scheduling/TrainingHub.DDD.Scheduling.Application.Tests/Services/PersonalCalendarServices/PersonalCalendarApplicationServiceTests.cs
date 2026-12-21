using TrainingHub.Shared;
using TrainingHub.DDD.Scheduling.Application.Services.PersonalCalendarServices;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.PersonalCalendarServices;

/// <summary>Exercise personal calendars through the Application Service.</summary>
public sealed class PersonalCalendarApplicationServiceTests : PersonalCalendarQueryTests
{
    /// <inheritdoc />
    protected override Task<PagedResult<PersonalCalendarEntryDto>> ReadAsync(PersonalCalendarQuery query, ICurrentUserService caller, PageRequest paging)
        => new PersonalCalendarApplicationService(query, caller).GetAsync(paging, CancellationToken.None);
}
