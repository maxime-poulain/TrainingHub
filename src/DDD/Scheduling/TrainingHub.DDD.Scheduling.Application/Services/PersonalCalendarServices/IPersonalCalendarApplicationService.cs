using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

namespace TrainingHub.DDD.Scheduling.Application.Services.PersonalCalendarServices;

/// <summary>Read the signed-in member’s personal calendar.</summary>
public interface IPersonalCalendarApplicationService
{
    /// <summary>One page of confirmed commitments.</summary>
    Task<PagedResult<PersonalCalendarEntryDto>> GetAsync(PageRequest paging, CancellationToken cancellationToken);

    /// <summary>Every commitment, to be written to a calendar file (CAL-13).</summary>
    Task<PersonalCalendarExportDto> GetExportAsync(CancellationToken cancellationToken);
}
