using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The number of participants below which a session is not worth delivering.
/// </summary>
/// <remarks>
/// A type of its own rather than a <see cref="Capacity"/>: both count people, and that is where
/// the resemblance ends. One is an upper bound the session enforces at every enrollment, the other
/// a threshold read once, when enrollment closes.
/// </remarks>
public sealed class MinimumParticipants : ValueObject
{
    /// <summary>
    /// The smallest threshold that means something.
    /// </summary>
    public const int Minimum = 1;

    /// <summary>
    /// The number of participants required.
    /// </summary>
    public int Count { get; private init; }

    private MinimumParticipants(int count)
    {
        Count = count;
    }

    /// <summary>
    /// Builds a <see cref="MinimumParticipants"/> from a number of participants.
    /// </summary>
    /// <param name="count">The number of participants required.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<MinimumParticipants> Create(int count)
    {
        if (count < Minimum)
        {
            return Result<MinimumParticipants>.Failure(TrainingSessionErrorCodes.InvalidMinimumParticipants,
                "A minimum number of participants is at least one.");
        }

        return Result<MinimumParticipants>.Success(new MinimumParticipants(count));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Count;
    }
}
