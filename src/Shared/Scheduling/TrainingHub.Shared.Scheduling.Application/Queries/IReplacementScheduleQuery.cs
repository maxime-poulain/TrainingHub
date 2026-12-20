using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Published duties, filtered to the caller's own teaching and invitations outside administration.</summary>
public interface IReplacementScheduleQuery
{
    /// <summary>Read a page of sessions without participant or private calendar data.</summary>
    Task<PagedResult<ReplacementSessionDto>> GetAsync(bool administration, PageRequest paging, CancellationToken cancellationToken);
}
