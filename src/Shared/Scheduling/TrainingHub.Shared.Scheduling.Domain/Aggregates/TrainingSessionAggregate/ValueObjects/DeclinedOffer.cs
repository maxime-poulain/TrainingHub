using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// The refusal of an onsite seat, by a member who declined it or let its deadline pass (WAI-16).
/// </summary>
public sealed class DeclinedOffer : ValueObject
{
    /// <summary>Who refused the seat.</summary>
    public UserId Member { get; private init; }

    /// <summary>
    /// When they declined, or the deadline they let pass, however late somebody notices it. It ends the requests made
    /// before that instant.
    /// </summary>
    public DateTimeOffset DeclinedAt { get; private init; }

    private DeclinedOffer(UserId member, DateTimeOffset declinedAt)
    {
        Member = member;
        DeclinedAt = declinedAt;
    }

    /// <summary>Records who refused a seat, and when.</summary>
    /// <param name="member">Who refused it.</param>
    /// <param name="declinedAt">When they declined, or the deadline they let pass.</param>
    /// <returns>The refusal: nothing refuses it today.</returns>
    public static Result<DeclinedOffer> Create(UserId member, DateTimeOffset declinedAt)
    {
        ArgumentNullException.ThrowIfNull(member);
        return Result<DeclinedOffer>.Success(By(member, declinedAt));
    }

    internal static DeclinedOffer By(UserId member, DateTimeOffset declinedAt) => new(member, declinedAt);

    /// <summary>Whether a request had been made by then, and so ends with the refusal.</summary>
    internal bool Ends(UserId member, DateTimeOffset? requestedAt) => member == Member && requestedAt < DeclinedAt;

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Member;
        yield return DeclinedAt;
    }
}
