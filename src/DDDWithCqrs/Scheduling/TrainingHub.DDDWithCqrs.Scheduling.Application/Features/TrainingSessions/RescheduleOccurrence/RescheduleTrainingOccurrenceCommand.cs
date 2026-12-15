using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RescheduleOccurrence;

/// <summary>
/// Reschedules an occurrence of one of the caller's published sessions, and keeps the trace.
/// </summary>
/// <remarks>
/// An action that leaves a record rather than an edit of a copy, so it carries no version
/// (ADR 0010): the occurrence's history says what happened, and the row version still guards the
/// save. A <c>Planned</c> move is recorded at least 48 hours ahead; an <c>Unforeseen</c> one owes
/// no notice. The note is confidential.
/// </remarks>
public sealed class RescheduleTrainingOccurrenceCommand : ICommand<Result>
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
    /// Why it moves: <c>Planned</c> or <c>Unforeseen</c>.
    /// </summary>
    public string Reason { get; init; } = null!;

    /// <summary>
    /// What the trainer wants to add, if anything. Confidential.
    /// </summary>
    public string? Note { get; init; }
}

/// <summary>
/// Handles <see cref="RescheduleTrainingOccurrenceCommand"/>.
/// </summary>
/// <remarks>
/// The request is read first, at the instant the handler read, so a bad hour, reason or note costs
/// no load. Then <see cref="RequestedReschedule.ApplyTo"/> asks
/// <see cref="TrainingSessionPlanningDomainService.RescheduleOccurrence"/>, which moves the
/// occurrence in the session and the calendar together (ADR 0117), and
/// <see cref="OwnTrainingSessionChange.DecideWithTheCalendarAsync"/> saves both.
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="currentUserService">The caller: their account records the move, as the session's trainer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class RescheduleTrainingOccurrenceCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RescheduleTrainingOccurrenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RescheduleTrainingOccurrenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var occurrenceId = TrainingOccurrenceId.Create(request.TrainingOccurrenceId);
        var account = UserId.Create(currentUserService.UserId);

        return await RequestedReschedule
            .Create(request.Day, request.StartsAt, request.EndsAt, request.Reason, request.Note)
            .MatchAsync(
                async reschedule => await OwnTrainingSessionChange.DecideWithTheCalendarAsync(
                    trainingSessionRepository,
                    trainerCalendarRepository,
                    unitOfWork,
                    TrainerId.Create(currentUserService.TrainerId),
                    request.TrainingSessionId,
                    (trainingSession, trainerCalendar) =>
                        reschedule.ApplyTo(trainingSession, trainerCalendar, occurrenceId, account, now),
                    cancellationToken),
                Result.FailureAsync);
    }
}
