using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.JoinWaitingList;

/// <summary>Requests a whole-session onsite place.</summary>
public sealed class JoinWaitingListCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IParticipantVerification participantVerification,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<JoinWaitingListCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(JoinWaitingListCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await EnrollmentChange.ChangeWaitingListAsync(
            trainingSessionRepository, enrollmentRepository, participantVerification, unitOfWork,
            new WaitingListRequest(request.TrainingSessionId, null,
                UserId.Create(currentUserService.UserId),
                currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null),
            timeProvider.GetUtcNow(), cancellationToken);
    }
}
