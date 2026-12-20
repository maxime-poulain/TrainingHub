using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Unpublish;

/// <summary>
/// Returns the caller's published session to draft before its first enrollment and first occurrence.
/// </summary>
/// <remarks>
/// An action on the session rather than an edit of what it says, so it carries no version: the
/// session refuses by name to be unpublished twice (ADR 0010).
/// </remarks>
public sealed class UnpublishTrainingSessionCommand : ICommand<Result>
{
    /// <summary>
    /// The session to unpublish.
    /// </summary>
    public Guid TrainingSessionId { get; init; }
}

/// <summary>
/// Handles <see cref="UnpublishTrainingSessionCommand"/>.
/// </summary>
/// <remarks>
/// The session decides, at the instant the handler read: nobody enrolled, not over, not kept for
/// its participants. <see cref="OwnTrainingSessionChange"/> guards and saves it. The hours its
/// occurrences hold in the trainer's calendar stay held, so the calendar is not loaded.
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="timeProvider">The clock, read once.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class UnpublishTrainingSessionCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<UnpublishTrainingSessionCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(UnpublishTrainingSessionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();

        var unpublishingResult = await OwnTrainingSessionChange.ActAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            trainingSession => Task.FromResult(trainingSession.Unpublish(now)),
            cancellationToken);

        return unpublishingResult.Match(_ => Result.Success(), Result.Failure);
    }
}
