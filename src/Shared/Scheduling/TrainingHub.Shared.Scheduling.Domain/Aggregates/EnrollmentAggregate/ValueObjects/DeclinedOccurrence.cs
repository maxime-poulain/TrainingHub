using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// One occurrence a participant declined after it was moved to a time they never agreed to, while
/// keeping their enrollment for the others (ADR 0196).
/// </summary>
/// <remarks>
/// A decision, not an absence: the seat was given back before the occurrence started, so no
/// attendance is expected and no mark is taken. It is final for that occurrence, wherever it moves next.
/// </remarks>
public sealed class DeclinedOccurrence : ValueObject
{
    /// <summary>The occurrence declined.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private init; }

    /// <summary>The start the participant declined.</summary>
    public DateTimeOffset DeclinedStart { get; private init; }

    /// <summary>When they declined it.</summary>
    public DateTimeOffset DeclinedAt { get; private init; }

    private DeclinedOccurrence(TrainingOccurrenceId trainingOccurrenceId, DateTimeOffset declinedStart, DateTimeOffset declinedAt)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        if (declinedAt >= declinedStart)
        {
            throw new InvalidOperationException("An occurrence is declined before it starts.");
        }

        TrainingOccurrenceId = trainingOccurrenceId;
        DeclinedStart = declinedStart.ToUniversalTime();
        DeclinedAt = declinedAt.ToUniversalTime();
    }

    /// <summary>
    /// Records a refusal of an occurrence's new start, possible until that start.
    /// </summary>
    /// <param name="trainingOccurrenceId">The occurrence declined.</param>
    /// <param name="declinedStart">The start being declined.</param>
    /// <param name="declinedAt">The present instant.</param>
    /// <returns>The refusal, or a failure once the occurrence has started.</returns>
    public static Result<DeclinedOccurrence> Create(
        TrainingOccurrenceId trainingOccurrenceId, DateTimeOffset declinedStart, DateTimeOffset declinedAt)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);

        return declinedAt < declinedStart
            ? Result<DeclinedOccurrence>.Success(new DeclinedOccurrence(trainingOccurrenceId, declinedStart, declinedAt))
            : Result<DeclinedOccurrence>.Failure(EnrollmentErrorCodes.DeclineTooLate,
                "This class has started. It can no longer be declined.");
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return TrainingOccurrenceId;
        yield return DeclinedStart;
        yield return DeclinedAt;
    }
}
