using TrainingHub.Shared;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainerCalendars;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainerCalendarServices;

/// <inheritdoc />
public sealed class TrainerCalendarApplicationService(
    ITrainerCalendarRepository repository,
    ICurrentUserService currentUserService,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider) : ITrainerCalendarApplicationService
{
    private TrainerId Caller => TrainerId.Create(currentUserService.TrainerId);

    /// <inheritdoc />
    public async Task<TrainerCalendarDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var calendar = await repository.ReadByTrainerIdAsync(Caller, cancellationToken);
        return calendar is null ? TrainerCalendarProjections.Empty : TrainerCalendarProjections.From(
            calendar.Unavailabilities, calendar.Commitments, calendar.RowVersion, timeProvider.GetUtcNow());
    }

    /// <inheritdoc />
    public async Task<Result<Guid>> CreateUnavailabilityAsync(
        UnavailabilityRequest request, byte[] expectedVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var id = UnavailabilityId.Generate();
        var result = await TrainerCalendarChange.ApplyAsync(
            repository, unitOfWork, Caller, null, expectedVersion, now,
            calendar => Interval(id, request).Match(
                interval => calendar.DeclareUnavailability(interval, now), Result.Failure), cancellationToken);

        return result.Match(() => Result<Guid>.Success(id.Value), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    public Task<Result> ChangeUnavailabilityAsync(
        Guid id, UnavailabilityRequest request, byte[] expectedVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        var intervalId = UnavailabilityId.Create(id);
        return TrainerCalendarChange.ApplyAsync(
            repository, unitOfWork, Caller, intervalId, expectedVersion, now,
            calendar => Interval(intervalId, request).Match(
                interval => calendar.ChangeUnavailability(interval, now), Result.Failure), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> RemoveUnavailabilityAsync(
        Guid id, byte[] expectedVersion, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var intervalId = UnavailabilityId.Create(id);
        return TrainerCalendarChange.ApplyAsync(
            repository, unitOfWork, Caller, intervalId, expectedVersion, now,
            calendar => calendar.RemoveUnavailability(intervalId, now), cancellationToken);
    }

    private static Result<Unavailability> Interval(UnavailabilityId id, UnavailabilityRequest request)
        => Unavailability.CreateInBrusselsTime(id, request.StartDay, request.StartsAt, request.EndDay, request.EndsAt);
}
