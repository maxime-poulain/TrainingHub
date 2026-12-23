using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.AddOccurrences;

/// <summary>Confirms the explicit occurrences after review.</summary>
public sealed record AddTrainingOccurrencesCommand(Guid TrainingSessionId, OccurrenceSelectionRequest Selection)
    : ICommand<Result>;

/// <summary>Checks and saves all selected dates against one session and calendar version.</summary>
public sealed class AddTrainingOccurrencesCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<AddTrainingOccurrencesCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(AddTrainingOccurrencesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var schedules = request.Selection.ResolveSchedules();
        var now = timeProvider.GetUtcNow();
        return await OwnTrainingSessionChange.DecideWithTheCalendarAsync(
            trainingSessionRepository, trainerCalendarRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), request.TrainingSessionId,
            (session, calendar) => TrainingSessionPlanningDomainService.AddOccurrences(
                session, calendar, schedules, now),
            RoomReservation.ForSelection(schedules),
            (UserId.Create(currentUserService.UserId), attended => MemberCommitments.CheckSelection(schedules, attended)),
            cancellationToken);
    }
}
