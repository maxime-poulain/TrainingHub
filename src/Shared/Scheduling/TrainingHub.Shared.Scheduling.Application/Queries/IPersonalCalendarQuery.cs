using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>The caller’s confirmed attendance and assigned teaching across sessions.</summary>
public interface IPersonalCalendarQuery
{
    /// <summary>Return appointments in chronological order, then occurrences awaiting a date.</summary>
    Task<PagedResult<PersonalCalendarEntryDto>> GetAsync(ICurrentUserService caller, PageRequest paging, CancellationToken cancellationToken);
}
