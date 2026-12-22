using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;

/// <summary>The dates whoever hears of a make-up acts on: what was missed, and how long is left.</summary>
public sealed class MakeUpDates : ValueObject
{
    /// <summary>When the missed class started.</summary>
    public DateTimeOffset MissedStart { get; private init; }

    /// <summary>When the proposal expires, or <see langword="null"/> outside a proposal.</summary>
    public DateTimeOffset? ConfirmBy { get; private init; }

    /// <summary>The last start a make-up class may have.</summary>
    public DateTimeOffset ClosesAt => MissedStart + MakeUp.Window;

    private MakeUpDates(DateTimeOffset missedStart, DateTimeOffset? confirmBy)
    {
        MissedStart = missedStart;
        ConfirmBy = confirmBy;
    }

    /// <summary>Gathers the dates of a make-up.</summary>
    /// <param name="missedStart">When the missed class started.</param>
    /// <param name="confirmBy">When the proposal expires, for a proposal.</param>
    /// <returns>The dates, or a refusal when the answer could come after the last class that can make up for the missed one.</returns>
    public static Result<MakeUpDates> Create(DateTimeOffset missedStart, DateTimeOffset? confirmBy)
        => confirmBy > missedStart + MakeUp.Window
            ? Result<MakeUpDates>.Failure(MakeUpErrorCodes.TooLate, "A make-up class starts within ninety days of the missed class.")
            : Result<MakeUpDates>.Success(new MakeUpDates(missedStart, confirmBy));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return MissedStart;
        yield return ConfirmBy;
    }
}
