using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;

/// <summary>
/// Plans an occurrence of a training session.
/// </summary>
/// <remarks>
/// A day and two times of day, read in Brussels local time: that is how a trainer says when a
/// training takes place, and the domain is what turns the three into instants and refuses a time
/// the clocks skip or repeat.
/// </remarks>
public sealed class PlanTrainingOccurrenceCommand : ICommand<Result>
{
    /// <summary>
    /// The session the occurrence is added to.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The identifier of the occurrence, minted with the command so the caller can name what a
    /// bare <see cref="Result"/> cannot hand back.
    /// </summary>
    public Guid TrainingOccurrenceId { get; init; } = Guid.NewGuid();

    /// <summary>
    /// The day the occurrence takes place, in Brussels.
    /// </summary>
    public DateOnly Day { get; init; }

    /// <summary>
    /// The time of day the occurrence starts, in Brussels.
    /// </summary>
    public TimeOnly StartsAt { get; init; }

    /// <summary>
    /// The time of day the occurrence ends, in Brussels.
    /// </summary>
    public TimeOnly EndsAt { get; init; }
}

/// <summary>
/// Handles <see cref="PlanTrainingOccurrenceCommand"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two aggregates, one transaction.</b> The session decides whether the occurrence fits among
/// its own; the calendar decides whether the trainer is free, which one session cannot see.
/// <see cref="TrainingSessionPlanningDomainService"/> asks both and changes them together, so the
/// rule is written once for both stacks (ADR 0117); <see cref="OwnTrainingSessionChange"/> loads
/// them and saves them. Both are staged and committed by one save through
/// <see cref="ISchedulingUnitOfWork"/>, so neither is ever written without the other, and two
/// requests racing for the same slot meet on the calendar's version, where one of them loses.
/// </para>
/// <para>
/// <b>The clock is read once.</b> The same instant is handed to the session and to the calendar,
/// so the two are judged at the same moment (ADR 0113).
/// </para>
/// <para>
/// A session that is somebody else's is not found rather than refused, by the same guard every
/// use case of a session goes through (ADR 0122).
/// </para>
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once per use case.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class PlanTrainingOccurrenceCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<PlanTrainingOccurrenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(PlanTrainingOccurrenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var occurrenceId = TrainingOccurrenceId.Create(request.TrainingOccurrenceId);

        return await OccurrenceSchedule.CreateInBrusselsTime(request.Day, request.StartsAt, request.EndsAt).MatchAsync(
            async schedule => await OwnTrainingSessionChange.DecideWithTheCalendarAsync(
                trainingSessionRepository,
                trainerCalendarRepository,
                unitOfWork,
                TrainerId.Create(currentUserService.TrainerId),
                request.TrainingSessionId,
                (trainingSession, trainerCalendar) => TrainingSessionPlanningDomainService.PlanOccurrence(
                    trainingSession, trainerCalendar, occurrenceId, schedule, now),
                RoomReservation.ForDate(schedule),
                (UserId.Create(currentUserService.UserId), attended => MemberCommitments.Check([schedule], attended)),
                cancellationToken),
            Result.FailureAsync);
    }
}
