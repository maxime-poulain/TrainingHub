using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// One occurrence a participant named when they asked for a break, with the start they were shown
/// (ADR 0199). An occurrence moved since no longer answers what they asked for.
/// </summary>
public sealed class BreakOccurrence : ValueObject
{
    /// <summary>The occurrence, whose identity outlives a change of date.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private init; }

    /// <summary>The start the participant was shown.</summary>
    public DateTimeOffset StartsAt { get; private init; }

    private BreakOccurrence(TrainingOccurrenceId trainingOccurrenceId, DateTimeOffset startsAt)
    {
        TrainingOccurrenceId = trainingOccurrenceId;
        StartsAt = startsAt.ToUniversalTime();
    }

    /// <summary>Names an occurrence as it was shown.</summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="startsAt">The start shown.</param>
    /// <returns>The occurrence and that start, or a refusal when no start was given.</returns>
    public static Result<BreakOccurrence> Create(TrainingOccurrenceId trainingOccurrenceId, DateTimeOffset startsAt)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);

        return startsAt == default
            ? Result<BreakOccurrence>.Failure(EnrollmentErrorCodes.InvalidBreak, "Give the start you were shown for each class.")
            : Result<BreakOccurrence>.Success(new BreakOccurrence(trainingOccurrenceId, startsAt));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return TrainingOccurrenceId;
        yield return StartsAt;
    }
}
