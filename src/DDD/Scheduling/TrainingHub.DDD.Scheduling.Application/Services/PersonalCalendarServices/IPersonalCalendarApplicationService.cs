using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

namespace TrainingHub.DDD.Scheduling.Application.Services.PersonalCalendarServices;

/// <summary>Read the signed-in member’s personal calendar.</summary>
public interface IPersonalCalendarApplicationService
{
    /// <summary>One page of confirmed commitments.</summary>
    Task<PagedResult<PersonalCalendarEntryDto>> GetAsync(PageRequest paging, CancellationToken cancellationToken);
}
