using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingEntry;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.GetWaitingEntry;

/// <summary>Gets the caller’s active request and deadline.</summary>
public sealed class GetWaitingEntryByTrainingSessionIdQueryHandler(
    IWaitingEntryQuery waitingEntries, ICurrentUserService currentUserService, TimeProvider timeProvider)
    : IQueryHandler<GetWaitingEntryByTrainingSessionIdQuery, WaitingListDto>
{
    /// <inheritdoc />
    public async ValueTask<WaitingListDto> Handle(GetWaitingEntryByTrainingSessionIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await waitingEntries.GetWaitingListAsync(request.TrainingSessionId, currentUserService.UserId, timeProvider.GetUtcNow(), cancellationToken);
    }
}
