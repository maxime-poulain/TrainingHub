using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeOccurrenceSchedule;

/// <summary>
/// Moves an occurrence of one of the caller's sessions by an ordinary edit, which leaves no trace.
/// </summary>
/// <remarks>
/// An edit of what the session says, so it carries the version the caller read (ADR 0010).
/// Allowed until somebody enrolls or, once the session is published, until the occurrence begins;
/// after that a move is a reschedule.
/// </remarks>
public sealed class ChangeTrainingOccurrenceScheduleCommand : ICommand<Result>
{
    /// <summary>
    /// The session.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The occurrence to move.
    /// </summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>
    /// The day it moves to, in Brussels.
    /// </summary>
    public DateOnly Day { get; init; }

    /// <summary>
    /// The time of day it starts, in Brussels.
    /// </summary>
    public TimeOnly StartsAt { get; init; }

    /// <summary>
    /// The time of day it ends, in Brussels.
    /// </summary>
    public TimeOnly EndsAt { get; init; }

    /// <summary>
    /// The version the caller read, from <c>If-Match</c>: the change applies to it or not at all.
    /// </summary>
    public byte[] ExpectedVersion { get; init; } = [];
}

/// <summary>
/// Handles <see cref="ChangeTrainingOccurrenceScheduleCommand"/>.
/// </summary>
/// <remarks>
/// The session and the trainer's calendar move the occurrence together, through
/// <see cref="TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule"/> (ADR 0117), and
/// <see cref="OwnTrainingSessionChange.EditWithTheCalendarAsync"/> saves both on the version the
/// caller read.
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class ChangeTrainingOccurrenceScheduleCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ChangeTrainingOccurrenceScheduleCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ChangeTrainingOccurrenceScheduleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var occurrenceId = TrainingOccurrenceId.Create(request.TrainingOccurrenceId);

        return await OccurrenceSchedule.CreateInBrusselsTime(request.Day, request.StartsAt, request.EndsAt).MatchAsync(
            async schedule => (await OwnTrainingSessionChange.EditWithTheCalendarAsync(
                    trainingSessionRepository,
                    trainerCalendarRepository,
                    unitOfWork,
                    TrainerId.Create(currentUserService.TrainerId),
                    request.TrainingSessionId,
                    request.ExpectedVersion,
                    (trainingSession, trainerCalendar) => TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                        trainingSession, trainerCalendar, occurrenceId, schedule, now),
                    RoomReservation.ForDate(schedule, occurrenceId),
                    (UserId.Create(currentUserService.UserId), attended => MemberCommitments.Check([schedule], attended)),
                    cancellationToken))
                .Match(_ => Result.Success(), Result.Failure),
            Result.FailureAsync);
    }
}
