using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetClasses;

/// <summary>Pages the classes that may make up for one the caller missed (ADR 0200).</summary>
/// <param name="EnrollmentId">The caller's enrollment.</param>
/// <param name="TrainingOccurrenceId">The missed class.</param>
/// <param name="Paging">The page.</param>
public sealed record GetMakeUpClassesByMissedOccurrenceQuery(Guid EnrollmentId, Guid TrainingOccurrenceId, PageRequest Paging)
    : IQuery<PagedResult<MakeUpClassDto>?>;
