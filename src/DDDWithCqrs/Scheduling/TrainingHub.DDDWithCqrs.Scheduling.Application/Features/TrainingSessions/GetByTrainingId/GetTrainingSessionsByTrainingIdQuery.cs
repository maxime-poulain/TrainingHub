using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetByTrainingId;

/// <summary>
/// Reads one page of the caller's sessions of one of their trainings, whatever their status.
/// </summary>
/// <remarks>
/// Named for the training, which identifies the answer; the caller only scopes it (ADR 0081), and a
/// training that is somebody else's answers an empty page (ADR 0122).
/// </remarks>
public sealed class GetTrainingSessionsByTrainingIdQuery : IQuery<PagedResult<TrainingSessionDto>>
{
    /// <summary>The training.</summary>
    public Guid TrainingId { get; init; }

    /// <summary>The page asked for.</summary>
    public PageRequest Paging { get; init; } = new();
}
