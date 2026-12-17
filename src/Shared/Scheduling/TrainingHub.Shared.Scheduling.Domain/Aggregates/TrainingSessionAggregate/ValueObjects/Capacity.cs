using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How many seats a room offers.
/// </summary>
/// <remarks>
/// At least one: a room nobody can sit in is not offered at all, and a session says that with its
/// <see cref="DeliveryMode"/> rather than with a capacity of zero. A remote room has none: it holds
/// whoever joins it (ADR 0141).
/// </remarks>
public sealed class Capacity : ValueObject
{
    /// <summary>
    /// The fewest seats a capacity may count.
    /// </summary>
    public const int Minimum = 1;

    /// <summary>
    /// The number of seats.
    /// </summary>
    public int Seats { get; private init; }

    private Capacity(int seats)
    {
        Seats = seats;
    }

    /// <summary>
    /// Builds a <see cref="Capacity"/> from a number of seats.
    /// </summary>
    /// <param name="seats">The number of seats offered.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<Capacity> Create(int seats)
    {
        if (seats < Minimum)
        {
            return Result<Capacity>.Failure(TrainingSessionErrorCodes.InvalidCapacity,
                "A capacity counts at least one seat.");
        }

        return Result<Capacity>.Success(new Capacity(seats));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Seats;
    }
}
