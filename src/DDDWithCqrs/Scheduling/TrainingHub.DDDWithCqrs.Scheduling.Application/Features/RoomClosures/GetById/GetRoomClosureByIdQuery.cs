using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetById;

/// <summary>Reads one room closure with the classes it affects (ADR 0205).</summary>
/// <param name="RoomClosureId">The closure.</param>
public sealed record GetRoomClosureByIdQuery(Guid RoomClosureId) : IQuery<RoomClosureDto?>;
