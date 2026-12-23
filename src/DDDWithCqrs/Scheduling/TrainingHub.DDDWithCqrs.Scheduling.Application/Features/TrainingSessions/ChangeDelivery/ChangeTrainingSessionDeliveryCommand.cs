using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;

/// <summary>
/// Says how a training session is delivered, or changes it.
/// </summary>
/// <remarks>
/// The mode, and the place and the remote room each sent whole or not at all, in the factory's
/// own vocabulary. Which of them a mode needs, and which it has no use for, is the domain's rule: a
/// part that is missing or out of place is refused by <see cref="DeliveryConfiguration"/> rather
/// than guessed here.
/// </remarks>
public sealed class ChangeTrainingSessionDeliveryCommand : ICommand<Result>
{
    /// <summary>
    /// The session to describe.
    /// </summary>
    public Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The name of the delivery mode: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.
    /// </summary>
    public string Mode { get; init; } = null!;

    /// <summary>
    /// The place, for a session delivered on site.
    /// </summary>
    public TrainingLocationParts? Place { get; init; }

    /// <summary>
    /// The seats of the room.
    /// </summary>
    public int? OnsiteCapacity { get; init; }

    /// <summary>
    /// The remote room, for a session delivered remotely.
    /// </summary>
    public RemoteAccessParts? RemoteRoom { get; init; }

    /// <summary>
    /// The version the caller read, from <c>If-Match</c>: the change applies to it or not at all.
    /// </summary>
    public byte[] ExpectedVersion { get; init; } = [];
}

/// <summary>
/// Handles <see cref="ChangeTrainingSessionDeliveryCommand"/>.
/// </summary>
/// <remarks>
/// The handler builds the change; <see cref="OwnTrainingSessionChange"/> makes it on the version the
/// caller read, and refuses a session that moved since rather than overwriting it (ADR 0010).
/// </remarks>
/// <param name="trainingSessionRepository">Where the session is loaded and staged.</param>
/// <param name="trainerCalendarRepository">Where the trainer's commitments are checked.</param>
/// <param name="currentUserService">The caller, as a trainer, who must be the session's.</param>
/// <param name="timeProvider">The clock, read once for the whole change.</param>
/// <param name="unitOfWork">The Scheduling context's own unit of work (ADR 0114).</param>
public sealed class ChangeTrainingSessionDeliveryCommandHandler(
    ITrainingSessionRepository trainingSessionRepository,
    ITrainerCalendarRepository trainerCalendarRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork)
    : ICommandHandler<ChangeTrainingSessionDeliveryCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(ChangeTrainingSessionDeliveryCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var deliveryResult = DeliveryConfigurationFactory.Create(
            request.Mode, request.Place, request.OnsiteCapacity, request.RemoteRoom);
        var now = timeProvider.GetUtcNow();
        var changeResult = await OwnTrainingSessionChange.EditWithTheCalendarAsync(
            trainingSessionRepository,
            trainerCalendarRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            request.TrainingSessionId,
            request.ExpectedVersion,
            (trainingSession, trainerCalendar) => deliveryResult.Match(
                delivery => TrainingSessionPlanningDomainService.ChangeDelivery(
                    trainingSession, trainerCalendar, delivery, now), Result.Failure),
            RoomReservation.ForDelivery(deliveryResult),
            cancellationToken: cancellationToken);

        return changeResult.Match(_ => Result.Success(), Result.Failure);
    }
}
