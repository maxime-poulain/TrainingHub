using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;

/// <summary>Lists the evaluations and refusals for one participant across all their enrollments.</summary>
public sealed class GetParticipantHistoryByParticipantIdQuery : IQuery<PagedResult<ParticipantHistoryEntryDto>>
{
    /// <summary>The participant's account.</summary>
    public Guid ParticipantId { get; init; }

    /// <summary>The page of history entries.</summary>
    public PageRequest Paging { get; init; } = new();
}
