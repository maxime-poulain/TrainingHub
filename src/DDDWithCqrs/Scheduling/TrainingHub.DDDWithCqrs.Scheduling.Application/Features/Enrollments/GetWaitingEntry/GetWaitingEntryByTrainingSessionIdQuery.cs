using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingEntry;

/// <summary>Gets the caller’s active request and deadline.</summary>
public sealed class GetWaitingEntryByTrainingSessionIdQuery : IQuery<WaitingEntryDto?>
{
    /// <summary>The TrainingSessionId from the route.</summary>
    public Guid TrainingSessionId { get; init; }
}
