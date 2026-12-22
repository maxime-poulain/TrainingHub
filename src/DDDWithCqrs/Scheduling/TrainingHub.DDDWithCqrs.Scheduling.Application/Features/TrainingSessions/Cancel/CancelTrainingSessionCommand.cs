using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;

/// <summary>
/// Cancels one of the caller's published sessions, for a cause they choose.
/// </summary>
/// <remarks>
/// An action rather than an edit, so it carries no version: the session refuses by name to be
/// canceled twice (ADR 0010). The cause is one of four — <c>TrainerUnavailable</c>,
/// <c>VenueUnavailable</c>, <c>InsufficientDemand</c>, <c>Other</c> — and what the trainer wants to
/// add goes into a confidential note.
/// </remarks>
public sealed class CancelTrainingSessionCommand : ICommand<Result>
{
    /// <summary>
    /// The session to cancel.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The name of the cause the trainer chose.
    /// </summary>
    public string Cause { get; init; } = null!;

    /// <summary>
    /// What the trainer wants to add, if anything. Confidential.
    /// </summary>
    public string? Note { get; init; }
}

/// <summary>
/// Handles <see cref="CancelTrainingSessionCommand"/>.
/// </summary>
/// <remarks>
/// The cancellation is built first, at the instant the handler read, so a cause or a note the
/// domain refuses costs no load. Then <see cref="OwnTrainingSessionChange.DecideWithTheCalendarAsync"/>
/// asks <see cref="TrainingSessionPlanningDomainService.Cancel"/>, which frees the trainer's hours,
/// and saves both aggregates (ADR 0117).
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="currentUserService">The caller: their account cancels, as the session's trainer.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class CancelTrainingSessionCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<CancelTrainingSessionCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CancelTrainingSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var cancellationResult = SessionCancellationFactory.ByTheTrainer(
            request.Cause, request.Note, UserId.Create(currentUserService.UserId), timeProvider.GetUtcNow());

        return await cancellationResult.MatchAsync(
            async decided => await OwnTrainingSessionChange.DecideWithTheCalendarAsync(
                trainingSessionRepository,
                trainerCalendarRepository,
                unitOfWork,
                TrainerId.Create(currentUserService.TrainerId),
                request.TrainingSessionId,
                (trainingSession, trainerCalendar) =>
                    TrainingSessionPlanningDomainService.Cancel(trainingSession, trainerCalendar, decided),
                cancellationToken: cancellationToken),
            Result.FailureAsync);
    }
}
