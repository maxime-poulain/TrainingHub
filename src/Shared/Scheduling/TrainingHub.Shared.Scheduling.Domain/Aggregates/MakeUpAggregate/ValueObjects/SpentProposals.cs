using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;

/// <summary>
/// How many of the three proposals a missed class gives have been used (ADR 0211).
/// </summary>
/// <remarks>
/// A running total for the absence: each new request starts from what the earlier ones used. A
/// proposal is used once its place was held for an answer that never came or was a refusal, or
/// once the participant gives up or misses the class they confirmed.
/// </remarks>
public sealed class SpentProposals : ValueObject
{
    /// <summary>How many proposals one missed class gives.</summary>
    public const int Limit = 3;

    /// <summary>None used. Every absence starts here.</summary>
    public static readonly SpentProposals None = new(0);

    /// <summary>The proposals used.</summary>
    public int Count { get; private init; }

    /// <summary>The proposals the trainers may still make.</summary>
    public int Left => Limit - Count;

    private SpentProposals(int count)
    {
        Count = count;
    }

    /// <summary>Counts the proposals an absence has used.</summary>
    /// <param name="count">The proposals used.</param>
    /// <returns>The count, or a refusal outside zero to <see cref="Limit"/>.</returns>
    public static Result<SpentProposals> Create(int count)
        => count is >= 0 and <= Limit
            ? Result<SpentProposals>.Success(new SpentProposals(count))
            : Result<SpentProposals>.Failure(MakeUpErrorCodes.NoProposalLeft, "The three make-up proposals of this absence have been used.");

    /// <summary>
    /// What an absence has used at an instant, a proposal nobody answered included before anybody gave its
    /// place back.
    /// </summary>
    /// <param name="makeUp">The make-up these proposals belong to.</param>
    /// <param name="host">The session of the class proposed, whatever became of it.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The proposals used then.</returns>
    public SpentProposals At(MakeUp makeUp, TrainingSession? host, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);

        return makeUp.SilenceCounts(host, now) ? WithOneMore() : this;
    }

    internal SpentProposals WithOneMore() => new(Count + 1);

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Count;
    }
}
