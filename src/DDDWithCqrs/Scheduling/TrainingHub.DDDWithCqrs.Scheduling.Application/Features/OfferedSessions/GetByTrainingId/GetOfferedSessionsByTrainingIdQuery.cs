using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.OfferedSessions.GetByTrainingId;

/// <summary>
/// Reads one page of the sessions of a training that anybody may enroll in now or soon: published,
/// open to newcomers, their enrollment not closed yet (ADR 0128).
/// </summary>
public sealed class GetOfferedSessionsByTrainingIdQuery : IQuery<PagedResult<OfferedSessionDto>>
{
    /// <summary>The training.</summary>
    public Guid TrainingId { get; init; }

    /// <summary>The page asked for.</summary>
    public PageRequest Paging { get; init; } = new();
}
