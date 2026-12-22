using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetByCurrentTrainer;

/// <summary>Pages what is open for the trainings the caller gives (ADR 0200).</summary>
/// <param name="Paging">The page.</param>
public sealed record GetMakeUpRequestsByCurrentTrainerQuery(PageRequest Paging)
    : IQuery<PagedResult<MakeUpRequestDto>>;
