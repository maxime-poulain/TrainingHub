using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Get;

/// <summary>Read the page made visible by the endpoint's authorization policy.</summary>
public sealed record GetReplacementSessionsByScopeQuery(bool Administration, PageRequest Paging)
    : IQuery<PagedResult<ReplacementSessionDto>>;
