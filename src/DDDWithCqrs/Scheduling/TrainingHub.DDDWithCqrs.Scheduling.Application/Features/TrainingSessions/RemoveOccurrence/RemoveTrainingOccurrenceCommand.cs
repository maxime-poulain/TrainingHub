using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RemoveOccurrence;

/// <summary>
/// Takes an occurrence out of one of the caller's sessions, and gives its hours back.
/// </summary>
/// <remarks>
/// An edit of what the session says, so it carries the version the caller read (ADR 0010).
/// Allowed until somebody enrolls, and never for the last occurrence of a published session or for
/// one of its occurrences that has begun.
/// </remarks>
public sealed class RemoveTrainingOccurrenceCommand : ICommand<Result>
{
    /// <summary>
    /// The session.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The occurrence to remove.
    /// </summary>
    public Guid TrainingOccurrenceId { get; init; }

    /// <summary>
    /// The version the caller read, from <c>If-Match</c>: the change applies to it or not at all.
    /// </summary>
    public byte[] ExpectedVersion { get; init; } = [];
}

/// <summary>
/// Handles <see cref="RemoveTrainingOccurrenceCommand"/>.
/// </summary>
/// <remarks>
/// <see cref="TrainingSessionPlanningDomainService.RemoveOccurrence"/> removes the occurrence and
/// frees the trainer (ADR 0117); <see cref="OwnTrainingSessionChange.EditWithTheCalendarAsync"/>
/// saves both on the version the caller read.
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's calendar is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class RemoveTrainingOccurrenceCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<RemoveTrainingOccurrenceCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RemoveTrainingOccurrenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var occurrenceId = TrainingOccurrenceId.Create(request.TrainingOccurrenceId);
        var removalResult = await OwnTrainingSessionChange.EditWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.ExpectedVersion,
            (trainingSession, trainerCalendar) =>
                TrainingSessionPlanningDomainService.RemoveOccurrence(trainingSession, trainerCalendar, occurrenceId, now),
            cancellationToken: cancellationToken);

        return removalResult.Match(_ => Result.Success(), Result.Failure);
    }
}
