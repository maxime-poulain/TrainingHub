using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingPriority;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetWaitingPriority;

/// <summary>Gets the seat held for the caller in a session of the training, or their oldest valid request.</summary>
public sealed class GetWaitingPriorityByTrainingIdQueryHandler(
    IWaitingEntryQuery waitingEntries, ICurrentUserService currentUserService, TimeProvider timeProvider)
    : IQueryHandler<GetWaitingPriorityByTrainingIdQuery, WaitingPriorityDto?>
{
    /// <inheritdoc />
    public async ValueTask<WaitingPriorityDto?> Handle(GetWaitingPriorityByTrainingIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await waitingEntries.GetPriorityAsync(request.TrainingId, currentUserService.UserId, timeProvider.GetUtcNow(), cancellationToken);
    }
}
