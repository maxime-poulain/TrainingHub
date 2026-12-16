using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;

/// <summary>
/// Sets the number of participants below which a training session is not worth delivering.
/// </summary>
/// <remarks>
/// A threshold the session measures against the seats it offers, and that freezes, like the rest
/// of what a participant was promised, at the first enrollment.
/// </remarks>
public sealed class ChangeTrainingSessionMinimumParticipantsCommand : ICommand<Result>
{
    /// <summary>
    /// The session to describe.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The threshold.
    /// </summary>
    public int MinimumParticipants { get; init; }

    /// <summary>
    /// The version the caller read, from <c>If-Match</c>: the change applies to it or not at all.
    /// </summary>
    public byte[] ExpectedVersion { get; init; } = [];
}

/// <summary>
/// Handles <see cref="ChangeTrainingSessionMinimumParticipantsCommand"/>.
/// </summary>
/// <remarks>
/// The handler builds the change; <see cref="OwnTrainingSessionChange"/> makes it on the version the
/// caller read, and refuses a session that moved since rather than overwriting it (ADR 0010).
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class ChangeTrainingSessionMinimumParticipantsCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ChangeTrainingSessionMinimumParticipantsCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ChangeTrainingSessionMinimumParticipantsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var changeResult = await OwnTrainingSessionChange.EditAsync(
            trainingSessionRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.ExpectedVersion,
            trainingSession => MinimumParticipants
                .Create(request.MinimumParticipants)
                .Match(trainingSession.ChangeMinimumParticipants, Result.Failure),
            cancellationToken);

        return changeResult.Match(_ => Result.Success(), Result.Failure);
    }
}
