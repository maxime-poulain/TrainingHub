using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetPage;

/// <summary>Reads one page of every room closure, the latest period first (ADR 0205).</summary>
/// <param name="Paging">The page.</param>
public sealed record GetRoomClosuresQuery(PageRequest Paging) : IQuery<PagedResult<RoomClosureDto>>;
