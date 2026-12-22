using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>The written reason for a reprimand, for its correction or for a reinstatement.</summary>
public sealed class DisciplinaryJustification : ValueObject
{
    /// <summary>What the decision maker wrote, without the spaces around it.</summary>
    public string Text { get; }

    private DisciplinaryJustification(string text) => Text = text;

    /// <summary>Accepts any text that says something.</summary>
    public static Result<DisciplinaryJustification> Create(string? text) => string.IsNullOrWhiteSpace(text)
        ? Result<DisciplinaryJustification>.Failure(EnrollmentErrorCodes.InvalidExplanation,
            "A reprimand, its correction and a reinstatement each require a written justification.")
        : Result<DisciplinaryJustification>.Success(new DisciplinaryJustification(text.Trim()));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Text;
    }
}
