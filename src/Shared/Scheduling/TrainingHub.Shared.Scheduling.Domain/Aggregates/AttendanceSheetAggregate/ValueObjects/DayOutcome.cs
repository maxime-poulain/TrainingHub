using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>
/// What became of a day, including one interrupted by cancellation (ADR 0145, ADR 0162).
/// </summary>
/// <remarks>
/// Final once recorded. The kinds stay apart, and a presumed day says it was presumed, so
/// that a refund policy can weigh an attested day and a presumed one differently.
/// </remarks>
public sealed class DayOutcome : ValueObject
{
    /// <summary>The trainer attested the day.</summary>
    public const string GivenName = "Given";

    /// <summary>The trainer declared the day not given.</summary>
    public const string NotGivenName = "NotGiven";

    /// <summary>The session was canceled during the day.</summary>
    public const string InterruptedName = "Interrupted";

    /// <summary>Nobody attested the day within the delay, so it is presumed given.</summary>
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
    /// Why the day was not given, present if and only if the outcome is <see cref="NotGivenName"/>.
    /// </summary>
    public NotGivenCause? Cause { get; private init; }

    /// <summary>
    /// What the trainer wrote about it, when they wrote anything. Confidential, like a cancellation's
    /// note (ADR 0132): it is never published and no notice carries it.
    /// </summary>
    public CancellationNote? Note { get; private init; }

    private DayOutcome(string kind, DateTimeOffset recordedAt, NotGivenCause? cause, CancellationNote? note)
    {
        Kind = kind;
        RecordedAt = recordedAt;
        Cause = cause;
        Note = note;
    }

    /// <summary>
    /// Whether this outcome says the day was given, attested or presumed.
    /// </summary>
    public bool SaysTheDayWasGiven => Kind is GivenName or PresumedGivenName;

    /// <summary>
    /// Records that a cancellation cut the day short, without asserting how much was delivered.
    /// </summary>
    /// <param name="canceledAt">The instant of cancellation.</param>
    /// <returns>The outcome with no copy of the session's confidential cancellation note.</returns>
    public static DayOutcome Interrupted(DateTimeOffset canceledAt)
        => new(InterruptedName, canceledAt.ToUniversalTime(), cause: null, note: null);

    /// <summary>
    /// The trainer attested the day.
    /// </summary>
    /// <param name="recordedAt">The present instant.</param>
    /// <returns>The outcome.</returns>
    public static DayOutcome Given(DateTimeOffset recordedAt)
        => new(GivenName, recordedAt.ToUniversalTime(), cause: null, note: null);

    /// <summary>
    /// The trainer declared the day not given.
    /// </summary>
    /// <param name="cause">Why.</param>
    /// <param name="note">What the trainer wrote, if anything.</param>
    /// <param name="recordedAt">The present instant.</param>
    /// <returns>The outcome.</returns>
    public static DayOutcome NotGiven(NotGivenCause cause, CancellationNote? note, DateTimeOffset recordedAt)
    {
        ArgumentNullException.ThrowIfNull(cause);

        return new DayOutcome(NotGivenName, recordedAt.ToUniversalTime(), cause, note);
    }

    /// <summary>
    /// Nobody attested the day, so it is presumed given.
    /// </summary>
    /// <param name="recordedAt">The present instant.</param>
    /// <returns>The outcome.</returns>
    public static DayOutcome PresumedGiven(DateTimeOffset recordedAt)
        => new(PresumedGivenName, recordedAt.ToUniversalTime(), cause: null, note: null);

    /// <summary>
    /// Builds an outcome from its parts, the way a store holds them.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="recordedAt">When it was recorded.</param>
    /// <param name="cause">The cause, which a day not given has and no other does.</param>
    /// <param name="note">The note, which only a day not given may carry.</param>
    /// <returns>The outcome, or a refusal when the parts do not make one.</returns>
    public static Result<DayOutcome> Create(string kind, DateTimeOffset recordedAt, NotGivenCause? cause, CancellationNote? note)
        => (kind, cause, note) switch
        {
            (GivenName, null, null) => Result<DayOutcome>.Success(Given(recordedAt)),
            (InterruptedName, null, null) => Result<DayOutcome>.Success(Interrupted(recordedAt)),
            (PresumedGivenName, null, null) => Result<DayOutcome>.Success(PresumedGiven(recordedAt)),
            (NotGivenName, not null, _) => Result<DayOutcome>.Success(NotGiven(cause, note, recordedAt)),
            _ => Result<DayOutcome>.Failure(AttendanceSheetErrorCodes.InvalidOutcome,
                "These parts do not make an outcome a day can have.")
        };

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Kind;
        yield return RecordedAt;
        yield return Cause;
        yield return Note;
    }
}
