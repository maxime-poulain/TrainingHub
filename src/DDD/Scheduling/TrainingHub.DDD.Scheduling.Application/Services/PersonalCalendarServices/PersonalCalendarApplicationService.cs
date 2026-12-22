using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDD.Scheduling.Application.Services.PersonalCalendarServices;

/// <summary>Read the signed-in member’s personal calendar.</summary>
public sealed class PersonalCalendarApplicationService(IPersonalCalendarQuery calendar, ICurrentUserService caller) : IPersonalCalendarApplicationService
{
    /// <inheritdoc />
    public Task<PagedResult<PersonalCalendarEntryDto>> GetAsync(PageRequest paging, CancellationToken cancellationToken)
        => calendar.GetAsync(caller, paging, cancellationToken);

    /// <inheritdoc />
    public Task<PersonalCalendarExportDto> GetExportAsync(CancellationToken cancellationToken)
        => calendar.GetExportAsync(caller, cancellationToken);
}
