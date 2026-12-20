using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>A declaration and a reservation compete for the same calendar version.</summary>
public static class TrainerCalendarChange
{
    /// <summary>Conceals other trainers' declarations and checks the version before applying an edit.</summary>
    public static async Task<Result> ApplyAsync(
        ITrainerCalendarRepository repository,
        ISchedulingUnitOfWork unitOfWork,
        TrainerId trainerId,
        UnavailabilityId? existingId,
        byte[] expectedVersion,
        DateTimeOffset now,
        Func<TrainerCalendar, Result> edit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(unitOfWork);
        ArgumentNullException.ThrowIfNull(expectedVersion);
        ArgumentNullException.ThrowIfNull(edit);

        var stored = await repository.GetByTrainerIdAsync(trainerId, cancellationToken);
        var calendar = stored ?? TrainerCalendar.OpenFor(trainerId);
        if (existingId is not null && !calendar.Unavailabilities.Any(interval => interval.Id == existingId && interval.EndsAt > now))
        {
            return Result.Failure(ErrorCodes.NotFound, "This declaration of unavailability was not found.");
        }

        var version = stored?.RowVersion ?? TrainerCalendarProjections.InitialVersion;
        if (!expectedVersion.AsSpan().SequenceEqual(version))
        {
            return Changed();
        }

        return await edit(calendar).MatchAsync(
            async () =>
            {
                if (stored is null)
                {
                    repository.Add(calendar);
                }
                else
                {
                    repository.Update(calendar);
                }

                try
                {
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                catch (Exception exception) when (exception is ConcurrencyConflictException or UniqueConstraintViolationException)
                {
                    return Changed();
                }

                return Result.Success();
            },
            Result.FailureAsync);
    }

    private static Result Changed()
        => Result.Failure(ErrorCodes.ConcurrencyConflict, "The calendar changed. Read it again before retrying.");
}
