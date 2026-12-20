using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>A formal reprimand and the administrative correction, if any, that set it aside.</summary>
public sealed class Reprimand : ValueObject
{
    /// <summary>The severity of this incident.</summary>
    public ReprimandSeverity Severity { get; }

    /// <summary>The account that issued the reprimand.</summary>
    public UserId RecordedBy { get; }

    /// <summary>The instant of the decision in UTC.</summary>
    public DateTimeOffset RecordedAt { get; }

    /// <summary>The reason for issuing the reprimand.</summary>
    public string Justification { get; }

    /// <summary>The administrator who set the reprimand aside.</summary>
    public UserId? CorrectedBy { get; }

    /// <summary>When the correction took effect.</summary>
    public DateTimeOffset? CorrectedAt { get; }

    /// <summary>The reason the original entry no longer counts.</summary>
    public string? CorrectionReason { get; }

    private Reprimand(ReprimandSeverity severity, UserId recordedBy, DateTimeOffset recordedAt, string justification,
        UserId? correctedBy, DateTimeOffset? correctedAt, string? correctionReason)
    {
        Severity = severity;
        RecordedBy = recordedBy;
        RecordedAt = recordedAt.ToUniversalTime();
        Justification = justification;
        CorrectedBy = correctedBy;
        CorrectedAt = correctedAt?.ToUniversalTime();
        CorrectionReason = correctionReason;
    }

    /// <summary>Keep the original incident even if it is later corrected.</summary>
    public static Result<Reprimand> Create(ReprimandSeverity severity, UserId recordedBy, DateTimeOffset recordedAt,
        string? justification, UserId? correctedBy = null, DateTimeOffset? correctedAt = null, string? correctionReason = null)
    {
        ArgumentNullException.ThrowIfNull(severity);
        ArgumentNullException.ThrowIfNull(recordedBy);
        if (string.IsNullOrWhiteSpace(justification) || correctedAt < recordedAt
            || (correctedBy is null) != (correctedAt is null)
            || (correctedBy is null ? correctionReason is not null : string.IsNullOrWhiteSpace(correctionReason)))
        {
            return Result<Reprimand>.Failure(EnrollmentErrorCodes.InvalidExplanation,
                "A reprimand and any subsequent correction each require a reason.");
        }

        return Result<Reprimand>.Success(new Reprimand(severity, recordedBy, recordedAt, justification.Trim(),
            correctedBy, correctedAt, correctionReason?.Trim()));
    }

    /// <summary>Two serious, three minor or one of each permit a human decision on this enrollment.</summary>
    public static bool IsThresholdMet(IEnumerable<Reprimand> reprimands, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reprimands);
        var serious = 0;
        var minor = 0;
        foreach (var item in reprimands.Where(reprimand => reprimand.RecordedAt <= now &&
                     (reprimand.CorrectedAt is null || reprimand.CorrectedAt > now)))
        {
            if (item.Severity == ReprimandSeverity.Serious)
            {
                serious++;
            }
            else
            {
                minor++;
            }
        }

        return serious >= 2 || minor >= 3 || (minor >= 1 && serious >= 1);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Severity;
        yield return RecordedBy;
        yield return RecordedAt;
        yield return Justification;
        yield return CorrectedBy;
        yield return CorrectedAt;
        yield return CorrectionReason;
    }
}
