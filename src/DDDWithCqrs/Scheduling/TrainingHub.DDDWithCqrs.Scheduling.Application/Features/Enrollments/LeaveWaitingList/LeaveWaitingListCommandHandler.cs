using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.LeaveWaitingList;

/// <summary>Removes the caller’s request, declining any offer.</summary>
public sealed class LeaveWaitingListCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IParticipantVerification participantVerification,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<LeaveWaitingListCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(LeaveWaitingListCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await EnrollmentChange.ChangeWaitingListAsync(
            trainingSessionRepository, enrollmentRepository, participantVerification, unitOfWork,
            new WaitingListRequest(request.TrainingSessionId, request.WaitingEntryId,
                UserId.Create(currentUserService.UserId),
                currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null),
            timeProvider.GetUtcNow(), cancellationToken);
    }
}
