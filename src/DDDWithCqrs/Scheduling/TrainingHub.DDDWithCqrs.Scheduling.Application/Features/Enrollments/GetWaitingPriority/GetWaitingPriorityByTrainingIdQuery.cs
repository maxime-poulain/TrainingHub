using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingPriority;

/// <summary>Gets the seat held for the caller in a session of the training, or their oldest valid request.</summary>
public sealed class GetWaitingPriorityByTrainingIdQuery : IQuery<WaitingPriorityDto?>
{
    /// <summary>The training from the route.</summary>
    public Guid TrainingId { get; init; }
}
