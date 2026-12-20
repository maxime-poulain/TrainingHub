using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Get;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainerReplacements.Get;

/// <summary>Read only the caller's assigned or invited occurrences outside administration.</summary>
public sealed class GetReplacementSessionsByScopeQueryHandler(IReplacementScheduleQuery schedule)
    : IQueryHandler<GetReplacementSessionsByScopeQuery, PagedResult<ReplacementSessionDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<ReplacementSessionDto>> Handle(GetReplacementSessionsByScopeQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await schedule.GetAsync(request.Administration, request.Paging, cancellationToken);
    }
}
