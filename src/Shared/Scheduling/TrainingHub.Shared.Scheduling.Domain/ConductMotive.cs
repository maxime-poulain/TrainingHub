using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Domain;

/// <summary>
/// A trainer's reason for refusing a participant. Evaluations use the same conduct vocabulary
/// and give their explanation in the evaluation's own comment.
/// </summary>
public sealed class ConductMotive : ValueObject
{
    /// <summary>The longest explanation a trainer can give for Other.</summary>
    public const int MaximumExplanationLength = 500;

    internal const string OtherName = "Other";

    /// <summary>The exact name chosen by the trainer.</summary>
    public string Name { get; private init; }

    /// <summary>The confidential explanation required for Other alone.</summary>
    public string? Explanation { get; private init; }

    private ConductMotive(string name, string? explanation)
    {
        Name = name;
        Explanation = explanation;
    }

    internal static bool IsKnown(string? name)
        => name is "NotActive" or "NotProactive" or "DisturbsOthers" or "ArrivesLate"
            or "RepeatedAbsences" or "DisrespectfulBehavior" or OtherName;

    /// <summary>Choose a motive and trim the explanation before measuring it.</summary>
    public static Result<ConductMotive> Create(string? name, string? explanation)
    {
        if (name is null || !IsKnown(name))
        {
            return Result<ConductMotive>.Failure(EnrollmentErrorCodes.InvalidMotive,
                "Choose a conduct motive for the refusal.");
        }

        var note = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim();
        var requiresExplanation = name == OtherName;
        if (requiresExplanation != (note is not null) || note?.Length > MaximumExplanationLength)
        {
            return Result<ConductMotive>.Failure(EnrollmentErrorCodes.InvalidExplanation,
                $"Only Other takes an explanation. It requires between 1 and {MaximumExplanationLength} characters.");
        }

        return Result<ConductMotive>.Success(new ConductMotive(name, note));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
        yield return Explanation;
    }
}
