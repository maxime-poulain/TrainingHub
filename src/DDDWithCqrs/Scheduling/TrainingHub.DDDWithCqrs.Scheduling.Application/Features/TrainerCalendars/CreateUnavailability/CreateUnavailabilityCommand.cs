using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.CreateUnavailability;

/// <summary>Creates a private interval on the caller's calendar.</summary>
public sealed class CreateUnavailabilityCommand : ICommand<Result>
{
    /// <summary>The identifier of the declaration.</summary>
    public Guid UnavailabilityId { get; init; } = Guid.NewGuid();

    /// <summary>The version read before this edit.</summary>
    public required byte[] ExpectedVersion { get; init; }

    /// <summary>The first day of unavailability in Brussels.</summary>
    public DateOnly StartDay { get; init; }

    /// <summary>The local start time.</summary>
    public TimeOnly StartsAt { get; init; }

    /// <summary>The date of the exclusive end in Brussels.</summary>
    public DateOnly EndDay { get; init; }

    /// <summary>The local end time.</summary>
    public TimeOnly EndsAt { get; init; }
}

/// <summary>Checks ownership and the version before changing the calendar alone.</summary>
public sealed class CreateUnavailabilityCommandHandler(
    ITrainerCalendarRepository repository,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : ICommandHandler<CreateUnavailabilityCommand, Result>
{
    /// <inheritdoc />
    public async ValueTask<Result> Handle(CreateUnavailabilityCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var id = UnavailabilityId.Create(request.UnavailabilityId);
        return await TrainerCalendarChange.ApplyAsync(
            repository, unitOfWork, TrainerId.Create(currentUserService.TrainerId), null, request.ExpectedVersion, now,
            calendar => Unavailability.CreateInBrusselsTime(
                id, request.StartDay, request.StartsAt, request.EndDay, request.EndsAt)
                .Match(interval => calendar.DeclareUnavailability(interval, now), Result.Failure),
            cancellationToken);
    }
}
