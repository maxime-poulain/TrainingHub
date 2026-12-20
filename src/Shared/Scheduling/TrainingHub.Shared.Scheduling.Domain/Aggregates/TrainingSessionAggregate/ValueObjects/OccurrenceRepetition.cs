using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>A preview of independent schedules. Only their confirmed dates are stored.</summary>
public sealed class OccurrenceRepetition : ValueObject
{
    /// <summary>Bounds the work of one preview or confirmation.</summary>
    public const int MaximumCount = 1000;

    /// <summary>Eligible local dates and their independently resolved instants.</summary>
    public IReadOnlyList<(DateOnly Day, OccurrenceSchedule Schedule)> Occurrences { get; }

    private OccurrenceRepetition(List<(DateOnly Day, OccurrenceSchedule Schedule)> occurrences)
    {
        Occurrences = occurrences.AsReadOnly();
    }

    /// <summary>Repeats both Brussels times, skipping a week or a day for each forbidden start.</summary>
    public static Result<OccurrenceRepetition> Create(
        DateOnly day, TimeOnly startsAt, TimeOnly endsAt, int count, string pattern)
    {
        var step = pattern switch
        {
            "Consecutive" => 1,
            "Weekly" when day.DayOfWeek != DayOfWeek.Sunday => 7,
            _ => 0
        };

        if (step == 0 || count is < 1 or > MaximumCount)
        {
            return InvalidRepetition();
        }

        var occurrences = new List<(DateOnly, OccurrenceSchedule)>(count);
        for (var number = day.DayNumber; number <= DateOnly.MaxValue.DayNumber; number += step)
        {
            var date = DateOnly.FromDayNumber(number);
            if (!BelgianCalendar.IsEligible(date))
            {
                continue;
            }

            var errors = new ErrorCollection();
            OccurrenceSchedule.CreateInBrusselsTime(date, startsAt, endsAt).Switch(
                schedule => occurrences.Add((date, schedule)), errors.AddErrors);
            if (errors.Any())
            {
                return Result<OccurrenceRepetition>.Failure(errors);
            }

            if (occurrences.Count == count)
            {
                return Result<OccurrenceRepetition>.Success(new OccurrenceRepetition(occurrences));
            }
        }

        return InvalidRepetition();
    }

    private static Result<OccurrenceRepetition> InvalidRepetition()
        => Result<OccurrenceRepetition>.Failure(TrainingSessionErrorCodes.InvalidRepetition,
            "Choose consecutive or weekly dates, a count from 1 to 1,000 and a start date that allows the full selection.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
        => Occurrences.Select(occurrence => occurrence.Schedule);
}
