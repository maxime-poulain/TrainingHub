using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.RemoveUnavailability;

/// <summary>Removes a private interval on the caller's calendar.</summary>
public sealed class RemoveUnavailabilityCommand : ICommand<Result>
{
    /// <summary>The identifier of the declaration.</summary>
    public Guid UnavailabilityId { get; init; }

    /// <summary>The version read before this edit.</summary>
    public required byte[] ExpectedVersion { get; init; }
}

/// <summary>Checks ownership and the version before changing the calendar alone.</summary>
public sealed class RemoveUnavailabilityCommandHandler(
    ITrainerCalendarRepository repository,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : ICommandHandler<RemoveUnavailabilityCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(RemoveUnavailabilityCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var id = UnavailabilityId.Create(request.UnavailabilityId);
        return await TrainerCalendarChange.ApplyAsync(
            repository, unitOfWork, TrainerId.Create(currentUserService.TrainerId), id, request.ExpectedVersion, now,
            calendar => calendar.RemoveUnavailability(id, now),
            cancellationToken);
    }
}
