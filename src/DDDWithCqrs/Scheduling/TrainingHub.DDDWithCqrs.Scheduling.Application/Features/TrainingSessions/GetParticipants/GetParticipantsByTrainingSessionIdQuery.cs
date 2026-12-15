using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetParticipants;

/// <summary>
/// Reads one page of the participants of one session, and only if the caller is its trainer.
/// </summary>
public sealed class GetParticipantsByTrainingSessionIdQuery : IQuery<PagedResult<SessionParticipantDto>?>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>The page asked for.</summary>
    public PageRequest Paging { get; init; } = new();
}
