using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>
/// The recorded outcome of one occurrence, including an interruption by cancellation
/// (ADR 0145, ADR 0162).
/// </summary>
/// <remarks>
/// The outcome cannot change. A refund policy can distinguish an occurrence the trainer
/// attested from one presumed given after the deadline.
/// </remarks>
public sealed class OccurrenceOutcome : ValueObject
{
    /// <summary>The trainer attested the occurrence.</summary>
    public const string GivenName = "Given";

    /// <summary>The trainer declared the occurrence not given.</summary>
    public const string NotGivenName = "NotGiven";

    /// <summary>The session was canceled during the occurrence.</summary>
    public const string InterruptedName = "Interrupted";

    /// <summary>Nobody attested the occurrence within the delay, so it is presumed given.</summary>
    public const string PresumedGivenName = "PresumedGiven";

    /// <summary>
    /// The kind of outcome, one of <see cref="GivenName"/>, <see cref="NotGivenName"/>, <see cref="InterruptedName"/> and
    /// <see cref="PresumedGivenName"/>.
    /// </summary>
    public string Kind { get; private init; }

    /// <summary>
    /// When the outcome was recorded, in UTC.
    /// </summary>
    public DateTimeOffset RecordedAt { get; private init; }

    /// <summary>
    /// Why the occurrence was not given, present if and only if the outcome is <see cref="NotGivenName"/>.
    /// </summary>
    public NotGivenCause? Cause { get; private init; }

    /// <summary>
    /// What the trainer wrote about it, when they wrote anything. Confidential, like a cancellation's
    /// note (ADR 0132): it is never published and no notice carries it.
    /// </summary>
    public CancellationNote? Note { get; private init; }

    /// <summary>Minutes declared or corrected, in write order. The original outcome remains intact.</summary>
    public IReadOnlyList<TeachingRecord> TeachingRecords { get; }

    /// <summary>Missing evidence is distinct from an explicit declaration of zero minutes.</summary>
    public int? TaughtMinutes => TeachingRecords.Count == 0 ? null : TeachingRecords[^1].Minutes;

    /// <summary>An administrator can review a presumption or correct an existing interruption declaration.</summary>
    public bool CanCorrectTaughtMinutes => Kind == PresumedGivenName || TaughtMinutes.HasValue;

    private OccurrenceOutcome(string kind, DateTimeOffset recordedAt, NotGivenCause? cause, CancellationNote? note,
        IReadOnlyList<TeachingRecord>? teachingRecords = null)
    {
        Kind = kind;
        RecordedAt = recordedAt;
        Cause = cause;
        Note = note;
        TeachingRecords = teachingRecords ?? [];
    }

    /// <summary>
    /// Whether this outcome says the occurrence was given, attested or presumed.
    /// </summary>
    public bool SaysTheOccurrenceWasGiven => Kind is GivenName or PresumedGivenName;

    /// <summary>
    /// Records that a cancellation cut the occurrence short, without asserting how much was delivered.
    /// </summary>
    /// <param name="canceledAt">The instant of cancellation.</param>
    /// <returns>The outcome with no copy of the session's confidential cancellation note.</returns>
    public static OccurrenceOutcome Interrupted(DateTimeOffset canceledAt)
        => new(InterruptedName, canceledAt.ToUniversalTime(), cause: null, note: null);

    /// <summary>
    /// The trainer attested the occurrence.
    /// </summary>
    /// <param name="recordedAt">The present instant.</param>
    /// <returns>The outcome.</returns>
    public static OccurrenceOutcome Given(DateTimeOffset recordedAt)
        => new(GivenName, recordedAt.ToUniversalTime(), cause: null, note: null);

    /// <summary>
    /// The trainer declared the occurrence not given.
    /// </summary>
    /// <param name="cause">Why.</param>
    /// <param name="note">What the trainer wrote, if anything.</param>
    /// <param name="recordedAt">The present instant.</param>
    /// <returns>The outcome.</returns>
    public static OccurrenceOutcome NotGiven(NotGivenCause cause, CancellationNote? note, DateTimeOffset recordedAt)
    {
        ArgumentNullException.ThrowIfNull(cause);

        return new OccurrenceOutcome(NotGivenName, recordedAt.ToUniversalTime(), cause, note);
    }

    /// <summary>
    /// Nobody attested the occurrence, so it is presumed given.
    /// </summary>
    /// <param name="recordedAt">The present instant.</param>
    /// <returns>The outcome.</returns>
    public static OccurrenceOutcome PresumedGiven(DateTimeOffset recordedAt)
        => new(PresumedGivenName, recordedAt.ToUniversalTime(), cause: null, note: null);

    /// <summary>
    /// Builds an outcome from its parts, the way a store holds them.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="recordedAt">When it was recorded.</param>
    /// <param name="cause">The cause, which an occurrence not given has and no other does.</param>
    /// <param name="note">The note, which only an occurrence not given may carry.</param>
    /// <param name="teachingRecords">Later declarations and administrative corrections, in order.</param>
    /// <returns>The outcome, or a refusal when the parts do not make one.</returns>
    public static Result<OccurrenceOutcome> Create(string kind, DateTimeOffset recordedAt, NotGivenCause? cause,
        CancellationNote? note, IReadOnlyList<TeachingRecord>? teachingRecords = null)
    {
        var result = (kind, cause, note) switch
        {
            (GivenName, null, null) => Result<OccurrenceOutcome>.Success(Given(recordedAt)),
            (InterruptedName, null, null) => Result<OccurrenceOutcome>.Success(Interrupted(recordedAt)),
            (PresumedGivenName, null, null) => Result<OccurrenceOutcome>.Success(PresumedGiven(recordedAt)),
            (NotGivenName, not null, _) => Result<OccurrenceOutcome>.Success(NotGiven(cause, note, recordedAt)),
            _ => Result<OccurrenceOutcome>.Failure(AttendanceSheetErrorCodes.InvalidOutcome,
                "These values do not form a valid occurrence outcome.")
        };

        if (teachingRecords is null || teachingRecords.Count == 0)
        {
            return result;
        }

        return result.Bind(outcome => outcome.RestoreTeachingRecords(teachingRecords));
    }

    internal OccurrenceOutcome WithoutNote() => new(Kind, RecordedAt, Cause, null, TeachingRecords);

    internal OccurrenceOutcome WithTeachingRecord(TeachingRecord record)
        => new(Kind, RecordedAt, Cause, Note, Array.AsReadOnly<TeachingRecord>([.. TeachingRecords, record]));

    private Result<OccurrenceOutcome> RestoreTeachingRecords(IReadOnlyList<TeachingRecord> records)
    {
        if (Kind == GivenName || records[0].IsAdministrative != (Kind == PresumedGivenName)
            || records.Skip(1).Any(record => !record.IsAdministrative))
        {
            return Result<OccurrenceOutcome>.Failure(AttendanceSheetErrorCodes.InvalidOutcome,
                "The teaching records do not match this occurrence outcome.");
        }

        return Result<OccurrenceOutcome>.Success(
            new OccurrenceOutcome(Kind, RecordedAt, Cause, Note, Array.AsReadOnly(records.ToArray())));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Kind;
        yield return RecordedAt;
        yield return Cause;
        yield return Note;
        foreach (var record in TeachingRecords)
        {
            yield return record;
        }
    }
}
