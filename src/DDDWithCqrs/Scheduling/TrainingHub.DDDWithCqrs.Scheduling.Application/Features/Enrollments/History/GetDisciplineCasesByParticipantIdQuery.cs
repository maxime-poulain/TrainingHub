using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;

/// <summary>Lists the participant's current sessions, newest first.</summary>
public sealed class GetDisciplineCasesByParticipantIdQuery : IQuery<PagedResult<DisciplineCaseDto>>
{
    /// <summary>The participant's account.</summary>
    public Guid ParticipantId { get; init; }

    /// <summary>The page of enrollments.</summary>
    public PageRequest Paging { get; init; } = new();
}
