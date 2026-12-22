using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetPrerequisites;

/// <summary>
/// Reads what a member confirms before taking a seat in a published session that takes newcomers (ADR 0203).
/// </summary>
public sealed class GetPrerequisitesByTrainingSessionIdQuery : IQuery<SessionPrerequisitesDto?>
{
    /// <summary>The session from the route.</summary>
    public Guid TrainingSessionId { get; init; }
}
