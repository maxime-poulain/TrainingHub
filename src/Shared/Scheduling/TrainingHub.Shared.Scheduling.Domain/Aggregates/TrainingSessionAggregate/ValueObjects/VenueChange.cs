using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// One confirmed move of an occurrence to another place: from where, to where, why, by whom and
/// when (ADR 0195).
/// </summary>
public sealed class VenueChange : ValueObject
{
    /// <summary>Where the occurrence was to be held until then.</summary>
    public OccurrenceVenue PreviousVenue { get; private init; }

    /// <summary>Where it is held from then on.</summary>
    public OccurrenceVenue NewVenue { get; private init; }

    /// <summary>Why. Confidential.</summary>
    public VenueChangeReason Reason { get; private init; }

    /// <summary>The account that confirmed the move.</summary>
    public UserId ChangedBy { get; private init; }

    /// <summary>When it was confirmed.</summary>
    public DateTimeOffset ChangedAt { get; private init; }

    private VenueChange(
        OccurrenceVenue previousVenue,
        OccurrenceVenue newVenue,
        VenueChangeReason reason,
        UserId changedBy,
        DateTimeOffset changedAt)
    {
        PreviousVenue = previousVenue;
        NewVenue = newVenue;
        Reason = reason;
        ChangedBy = changedBy;
        ChangedAt = changedAt;
    }

    /// <summary>
    /// Records a move from one place to another.
    /// </summary>
    /// <param name="previousVenue">Where the occurrence was to be held.</param>
    /// <param name="newVenue">Where it will be held instead.</param>
    /// <param name="reason">Why.</param>
    /// <param name="changedBy">The account that confirmed it.</param>
    /// <param name="changedAt">When.</param>
    /// <returns>The move, or a refusal when both venues are the same.</returns>
    public static Result<VenueChange> Create(
        OccurrenceVenue previousVenue,
        OccurrenceVenue newVenue,
        VenueChangeReason reason,
        UserId changedBy,
        DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(previousVenue);
        ArgumentNullException.ThrowIfNull(newVenue);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(changedBy);

        return previousVenue == newVenue
            ? Result<VenueChange>.Failure(TrainingSessionErrorCodes.VenueUnchanged,
                "The class is already held in this place, with this number of seats.")
            : Result<VenueChange>.Success(new VenueChange(previousVenue, newVenue, reason, changedBy, changedAt.ToUniversalTime()));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return PreviousVenue;
        yield return NewVenue;
        yield return Reason;
        yield return ChangedBy;
        yield return ChangedAt;
    }
}
