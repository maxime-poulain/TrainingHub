using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetByCurrentParticipant;

/// <summary>
/// One page of the caller's own enrollments, newest first, whatever became of them.
/// </summary>
/// <remarks>
/// Carries no participant: the name is the only place its scoping is written (ADR 0081, ADR 0086).
/// </remarks>
public sealed class GetEnrollmentsByCurrentParticipantQuery : IQuery<PagedResult<EnrollmentDto>>
{
    /// <summary>The page asked for.</summary>
    public PageRequest Paging { get; init; } = new();
}
