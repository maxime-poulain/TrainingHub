using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>What the trainer responsible for a session answered to a request for a break (ADR 0199).</summary>
public sealed class BreakDecision : ValueObject
{
    /// <summary>The trainer who answered.</summary>
    public TrainerId DecidedBy { get; private init; }

    /// <summary>When they answered.</summary>
    public DateTimeOffset DecidedAt { get; private init; }

    /// <summary>Whether the break was approved.</summary>
    public bool Approved { get; private init; }

    private BreakDecision(TrainerId decidedBy, DateTimeOffset decidedAt, bool approved)
    {
        DecidedBy = decidedBy;
        DecidedAt = decidedAt.ToUniversalTime();
        Approved = approved;
    }

    /// <summary>Records an answer.</summary>
    /// <param name="decidedBy">The trainer who answers.</param>
    /// <param name="requestedAt">When the break they answer was requested.</param>
    /// <param name="decidedAt">The present instant.</param>
    /// <param name="approved">Whether they approve the break.</param>
    /// <returns>The answer, or a refusal when it comes before the request.</returns>
    public static Result<BreakDecision> Create(
        TrainerId decidedBy, DateTimeOffset requestedAt, DateTimeOffset decidedAt, bool approved)
    {
        ArgumentNullException.ThrowIfNull(decidedBy);

        return decidedAt < requestedAt
            ? Result<BreakDecision>.Failure(EnrollmentErrorCodes.InvalidBreak, "A break is answered after it is requested.")
            : Result<BreakDecision>.Success(new BreakDecision(decidedBy, decidedAt, approved));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return DecidedBy;
        yield return DecidedAt;
        yield return Approved;
    }
}
