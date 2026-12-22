using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GetAccommodations;

/// <summary>
/// Read one page of a session's accommodation requests, in the scope the endpoint's authorization
/// fixed: the administration's, or the calling trainer's. <see langword="null"/> for a session the
/// caller answers for no class of.
/// </summary>
public sealed record GetAccommodationRequestsBySessionQuery(Guid TrainingSessionId, bool Administration, PageRequest Paging)
    : IQuery<PagedResult<AccommodationRequestDto>?>;
