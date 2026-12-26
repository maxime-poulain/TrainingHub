using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate.ValueObjects;

/// <summary>
/// What the removal of an answer costs its author. It counts for ninety days from the decision, and then for nothing.
/// </summary>
/// <remarks>It names neither the answer, nor its words, nor the administrator who removed it.</remarks>
public sealed class Warning : ValueObject
{
    /// <summary>
    /// How long a warning counts: ninety times twenty-four hours, whatever the calendar and the clocks do meanwhile.
    /// </summary>
    public static readonly TimeSpan Duration = TimeSpan.FromDays(90);

    /// <summary>Why the comment was reported.</summary>
    public ReportGround Ground { get; private init; }

    /// <summary>When the administrator removed the answer.</summary>
    public DateTimeOffset DecidedAt { get; private init; }

    /// <summary>The first instant at which it no longer counts.</summary>
    public DateTimeOffset EndsAt => DecidedAt + Duration;

    private Warning(ReportGround ground, DateTimeOffset decidedAt)
    {
        ArgumentNullException.ThrowIfNull(ground);

        Ground = ground;
        DecidedAt = decidedAt.ToUniversalTime();
    }

    /// <summary>Counts a removal from the instant it was decided.</summary>
    /// <param name="ground">Why the comment was reported.</param>
    /// <param name="decidedAt">When the administrator removed the answer.</param>
    /// <returns>The warning. Nothing refuses it today.</returns>
    public static Result<Warning> Create(ReportGround ground, DateTimeOffset decidedAt)
        => Result<Warning>.Success(new Warning(ground, decidedAt));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Ground;
        yield return DecidedAt;
    }
}
