using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// A participant's previous seat, new seat and time of change for one occurrence (ADR 0142).
/// </summary>
/// <remarks>
/// <see cref="SeatOn"/> reads the last change for that occurrence or falls back to the seat
/// selected at enrollment.
/// </remarks>
public sealed class OccurrenceSeatChange : ValueObject
{
    /// <summary>The occurrence whose seat changed.</summary>
    public TrainingOccurrenceId TrainingOccurrenceId { get; private init; }

    /// <summary>The seat the participant held for that occurrence until then.</summary>
    public DeliveryChoice PreviousSeat { get; private init; }

    /// <summary>The seat the participant holds for that occurrence since.</summary>
    public DeliveryChoice NewSeat { get; private init; }

    /// <summary>When the change was made.</summary>
    public DateTimeOffset ChangedAt { get; private init; }

    private OccurrenceSeatChange(
        TrainingOccurrenceId trainingOccurrenceId,
        DeliveryChoice previousSeat,
        DeliveryChoice newSeat,
        DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(previousSeat);
        ArgumentNullException.ThrowIfNull(newSeat);
        if (previousSeat == newSeat)
        {
            throw new InvalidOperationException("SeatChanges must identify two different seats.");
        }

        TrainingOccurrenceId = trainingOccurrenceId;
        PreviousSeat = previousSeat;
        NewSeat = newSeat;
        ChangedAt = changedAt.ToUniversalTime();
    }

    /// <summary>
    /// Creates a change of seat, which takes the participant to another seat than the one they had.
    /// </summary>
    /// <param name="trainingOccurrenceId">The occurrence whose seat changes.</param>
    /// <param name="previousSeat">The seat held until now.</param>
    /// <param name="newSeat">The seat taken.</param>
    /// <param name="changedAt">The present instant.</param>
    /// <returns>The change, or a refusal when both seats are the same.</returns>
    public static Result<OccurrenceSeatChange> Create(
        TrainingOccurrenceId trainingOccurrenceId,
        DeliveryChoice previousSeat,
        DeliveryChoice newSeat,
        DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(previousSeat);
        ArgumentNullException.ThrowIfNull(newSeat);

        if (newSeat == previousSeat)
        {
            return Result<OccurrenceSeatChange>.Failure(EnrollmentErrorCodes.SeatUnchanged,
                "A change of seat takes the participant to the other kind of seat.");
        }

        return Result<OccurrenceSeatChange>.Success(
            new OccurrenceSeatChange(trainingOccurrenceId, previousSeat, newSeat, changedAt));
    }

    /// <summary>
    /// Answers the seat a participant holds for one occurrence, given the changes they made and the
    /// seat they enrolled in.
    /// </summary>
    /// <param name="changes">The participant's changes of seat, in the order they happened.</param>
    /// <param name="trainingOccurrenceId">The occurrence asked about.</param>
    /// <param name="enrolledSeat">The seat the participant enrolled in.</param>
    /// <returns>The seat of their last change for that occurrence, or the seat they enrolled in.</returns>
    public static DeliveryChoice SeatOn(
        IEnumerable<OccurrenceSeatChange> changes,
        TrainingOccurrenceId trainingOccurrenceId,
        DeliveryChoice enrolledSeat)
    {
        ArgumentNullException.ThrowIfNull(changes);
        ArgumentNullException.ThrowIfNull(trainingOccurrenceId);
        ArgumentNullException.ThrowIfNull(enrolledSeat);

        return changes.LastOrDefault(change => change.TrainingOccurrenceId == trainingOccurrenceId)?.NewSeat
               ?? enrolledSeat;
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return TrainingOccurrenceId;
        yield return PreviousSeat;
        yield return NewSeat;
        yield return ChangedAt;
    }
}
