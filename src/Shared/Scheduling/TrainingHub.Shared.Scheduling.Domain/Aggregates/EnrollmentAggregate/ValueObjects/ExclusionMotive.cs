using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>The reason and explanation given to the participant during the exclusion meeting.</summary>
public sealed class ExclusionMotive : ValueObject
{
    /// <summary>The chosen conduct or serious offense.</summary>
    public string Code { get; private init; }

    /// <summary>The explanation of this decision only. Attendance observations stay private.</summary>
    public string? Explanation { get; private init; }

    /// <summary>Only these offenses permit immediate exclusion without prior reprimands.</summary>
    public bool PermitsImmediateExclusion => Code is "PhysicalAssault" or "DeathThreat" or "Harassment" or "Theft";

    private ExclusionMotive(string code, string? explanation)
    {
        Code = code;
        Explanation = explanation;
    }

    /// <summary>Accept an exclusion reason without expanding the vocabulary of a pre-start refusal.</summary>
    public static Result<ExclusionMotive> Create(string? code, string? explanation)
    {
        if (code is null || (!ConductMotive.IsKnown(code)
            && code is not ("ViolentBehavior" or "Threats" or "PhysicalAssault" or "DeathThreat" or "Harassment" or "Theft")))
        {
            return Result<ExclusionMotive>.Failure(EnrollmentErrorCodes.InvalidMotive,
                "Choose a recognized reason for exclusion.");
        }

        if (string.IsNullOrWhiteSpace(explanation))
        {
            return Result<ExclusionMotive>.Failure(EnrollmentErrorCodes.InvalidExplanation,
                "An exclusion requires a written justification.");
        }

        var note = explanation.Trim();
        return Result<ExclusionMotive>.Success(new ExclusionMotive(code, note));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Code;
        yield return Explanation;
    }
}
