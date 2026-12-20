using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>An earlier exclusion and the administrative decision that restored the enrollment.</summary>
public sealed class CorrectedExclusion : ValueObject
{
    /// <summary>The original decision maker.</summary>
    public UserId ExcludedBy { get; private init; }

    /// <summary>The original decision instant.</summary>
    public DateTimeOffset ExcludedAt { get; private init; }

    /// <summary>The original reason communicated to the participant.</summary>
    public ExclusionMotive Motive { get; private init; }

    /// <summary>The administrator who corrected this exclusion.</summary>
    public UserId CorrectedBy { get; private init; }

    /// <summary>The correction instant.</summary>
    public DateTimeOffset CorrectedAt { get; private init; }

    /// <summary>Why the administrator reversed this exclusion.</summary>
    public string Justification { get; }

    /// <summary>Evidence of delivery and signature preserved when the entitlement ends.</summary>
    public ExclusionDocument? Document { get; }

    /// <summary>A previously authorized payment needs review when its entitlement is canceled.</summary>
    public bool RequiresReconciliation => Document?.CanPay == true;

    private CorrectedExclusion(UserId excludedBy, DateTimeOffset excludedAt, ExclusionMotive motive,
        UserId correctedBy, DateTimeOffset correctedAt, string justification, ExclusionDocument? document)
    {
        ExcludedBy = excludedBy;
        ExcludedAt = excludedAt;
        Motive = motive;
        CorrectedBy = correctedBy;
        CorrectedAt = correctedAt;
        Justification = justification;
        Document = document;
    }

    /// <summary>Keep both decisions in chronological order.</summary>
    public static Result<CorrectedExclusion> Create(UserId excludedBy, DateTimeOffset excludedAt,
        ExclusionMotive motive, UserId correctedBy, DateTimeOffset correctedAt, string? justification, ExclusionDocument? document)
    {
        ArgumentNullException.ThrowIfNull(excludedBy);
        ArgumentNullException.ThrowIfNull(motive);
        ArgumentNullException.ThrowIfNull(correctedBy);
        if (string.IsNullOrWhiteSpace(justification))
        {
            return Result<CorrectedExclusion>.Failure(EnrollmentErrorCodes.InvalidExplanation,
                "Reinstatement requires a written justification.");
        }

        if (correctedAt < excludedAt || document?.DeliveredAt < excludedAt ||
            correctedAt < (document?.SignedAt ?? document?.RefusedAt ?? document?.DeliveredAt))
        {
            return Result<CorrectedExclusion>.Failure(EnrollmentErrorCodes.NotExcluded,
                "The enrollment was not excluded at the time of this correction.");
        }

        return Result<CorrectedExclusion>.Success(new CorrectedExclusion(excludedBy, excludedAt.ToUniversalTime(),
            motive, correctedBy, correctedAt.ToUniversalTime(), justification.Trim(), document));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return ExcludedBy;
        yield return ExcludedAt;
        yield return Motive;
        yield return CorrectedBy;
        yield return CorrectedAt;
        yield return Justification;
        yield return Document;
    }
}
