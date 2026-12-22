using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;

/// <summary>A private interval on the trainer's calendar, with an exclusive end.</summary>
public sealed class Unavailability : ValueObject
{
    /// <summary>The declaration being edited or removed.</summary>
    public UnavailabilityId Id { get; private init; }

    /// <summary>The first instant when the trainer is unavailable.</summary>
    public DateTimeOffset StartsAt { get; private init; }

    /// <summary>The instant when this interval stops blocking commitments.</summary>
    public DateTimeOffset EndsAt { get; private init; }

    private Unavailability(UnavailabilityId id, DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!IsOrdered(startsAt, endsAt))
        {
            throw new InvalidOperationException("Unavailabilities must end after they start.");
        }

        Id = id;
        StartsAt = startsAt.ToUniversalTime();
        EndsAt = endsAt.ToUniversalTime();
    }

    private static bool IsOrdered(DateTimeOffset start, DateTimeOffset end) => end > start;

    /// <summary>Records only the interval and the identity needed to change it.</summary>
    public static Result<Unavailability> Create(UnavailabilityId id, DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        ArgumentNullException.ThrowIfNull(id);

        if (!IsOrdered(startsAt, endsAt))
        {
            return Result<Unavailability>.Failure(TrainerCalendarErrorCodes.InvalidUnavailability,
                "Unavailability must end after it starts.");
        }

        return Result<Unavailability>.Success(new Unavailability(id, startsAt, endsAt));
    }

    /// <summary>Resolves both ends independently so that a period may span a clock change.</summary>
    public static Result<Unavailability> CreateInBrusselsTime(
        UnavailabilityId id, DateOnly startDay, TimeOnly startsAt, DateOnly endDay, TimeOnly endsAt)
    {
        var errors = new ErrorCollection();
        var start = BrusselsTime.Resolve(startDay, startsAt, errors);
        var end = BrusselsTime.Resolve(endDay, endsAt, errors);

        return errors.Match(() => Create(id, start, end), Result<Unavailability>.Failure);
    }

    /// <summary>A commitment may touch either end of the interval.</summary>
    public bool Overlaps(OccurrenceSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        return StartsAt < schedule.EndsAt && schedule.StartsAt < EndsAt;
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Id;
        yield return StartsAt;
        yield return EndsAt;
    }
}
