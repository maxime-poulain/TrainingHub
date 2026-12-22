using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Staff attest the individual meeting and the participant's response. A refusal remains in
/// the record after signing. The deadline affects authorization to pay, never the amount owed.
/// </summary>
public sealed class ExclusionDocument : ValueObject
{
    /// <summary>How the participant was told and given the justified decision.</summary>
    public HandoverStep MeetingMode { get; }

    /// <summary>The person who handed over the decision.</summary>
    public UserId DeliveredBy { get; }

    /// <summary>The single handover that starts the signing period.</summary>
    public DateTimeOffset DeliveredAt { get; }

    /// <summary>The final inclusive Brussels date, counting from the day after handover.</summary>
    public DateOnly SignatureDeadline => BrusselsTime.DayOf(DeliveredAt).AddDays(31);

    /// <summary>When the participant first refused to sign, if applicable.</summary>
    public DateTimeOffset? RefusedAt { get; }

    /// <summary>The staff member who witnessed the refusal.</summary>
    public UserId? RefusedBy { get; }

    /// <summary>When the participant signed, including a late signature.</summary>
    public DateTimeOffset? SignedAt { get; }

    /// <summary>The staff member who witnessed the signature.</summary>
    public UserId? SignatureRecordedBy { get; }

    /// <summary>Handwritten or electronic signature, once witnessed.</summary>
    public HandoverStep? SignatureMethod { get; }

    /// <summary>Whether this document authorizes payment while the exclusion is effective.</summary>
    public bool CanPay => SignedAt is { } signed && BrusselsTime.DayOf(signed) <= SignatureDeadline;

    private ExclusionDocument(HandoverStep mode, UserId author, DateTimeOffset deliveredAt,
        UserId? refusedBy, DateTimeOffset? refusedAt, HandoverStep? method, UserId? signatureRecordedBy, DateTimeOffset? signedAt)
    {
        MeetingMode = mode;
        DeliveredBy = author;
        DeliveredAt = deliveredAt.ToUniversalTime();
        RefusedBy = refusedBy;
        RefusedAt = refusedAt?.ToUniversalTime();
        SignatureMethod = method;
        SignatureRecordedBy = signatureRecordedBy;
        SignedAt = signedAt?.ToUniversalTime();
    }

    /// <summary>Build a handover and any subsequent evidence in chronological order.</summary>
    public static Result<ExclusionDocument> Create(HandoverStep mode, UserId author, DateTimeOffset deliveredAt,
        UserId? refusedBy = null, DateTimeOffset? refusedAt = null, HandoverStep? method = null,
        UserId? signatureRecordedBy = null, DateTimeOffset? signedAt = null)
    {
        ArgumentNullException.ThrowIfNull(mode);
        ArgumentNullException.ThrowIfNull(author);
        if (!mode.IsMeeting || (refusedBy is null) != (refusedAt is null)
            || (signatureRecordedBy is null) != (signedAt is null) || (method is null) != (signedAt is null)
            || method is { IsSignature: false }
            || refusedAt < deliveredAt || signedAt < (refusedAt ?? deliveredAt))
        {
            return Invalid();
        }

        return Result<ExclusionDocument>.Success(new ExclusionDocument(mode, author, deliveredAt, refusedBy,
            refusedAt, method, signatureRecordedBy, signedAt));
    }

    /// <summary>Record one refusal or a final signature without restarting the period.</summary>
    internal Result<ExclusionDocument> RecordResponse(HandoverStep step, UserId author, DateTimeOffset now)
    {
        if (SignedAt is not null)
        {
            return Invalid();
        }

        if (step.IsSignature)
        {
            return Create(MeetingMode, DeliveredBy, DeliveredAt, RefusedBy, RefusedAt, step, author, now);
        }

        return step == HandoverStep.Refused && RefusedAt is null
            ? Create(MeetingMode, DeliveredBy, DeliveredAt, author, now)
            : Invalid();
    }

    private static Result<ExclusionDocument> Invalid() => Result<ExclusionDocument>.Failure(
        EnrollmentErrorCodes.InvalidDocument, "The meeting, refusal and signature must be recorded in order.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return MeetingMode;
        yield return DeliveredBy;
        yield return DeliveredAt;
        yield return RefusedBy;
        yield return RefusedAt;
        yield return SignatureMethod;
        yield return SignatureRecordedBy;
        yield return SignedAt;
    }
}
