using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Why and when a session was canceled, and by whom when a person did it.
/// </summary>
/// <remarks>
/// Every cancellation records one, whoever decides it: the trainer, for a cause of their choosing,
/// or the domain itself, when a training or a trainer is withdrawn or a session falls below its
/// minimum. The notice its participants receive reads its cause, and nothing else (ADR 0132).
/// </remarks>
public sealed class SessionCancellation : ValueObject
{
    /// <summary>
    /// Why the session was canceled.
    /// </summary>
    public CancellationCause Cause { get; private init; }

    /// <summary>
    /// The instant the session was canceled, in UTC.
    /// </summary>
    public DateTimeOffset CanceledAt { get; private init; }

    /// <summary>
    /// The account that canceled the session, or <see langword="null"/> when the system did.
    /// </summary>
    public UserId? CanceledBy { get; private init; }

    /// <summary>
    /// What the trainer wrote about it, or <see langword="null"/> when nothing was. Confidential.
    /// </summary>
    public CancellationNote? Note { get; private init; }

    private SessionCancellation(CancellationCause cause, DateTimeOffset canceledAt, UserId? canceledBy, CancellationNote? note)
    {
        Cause = cause;
        CanceledAt = canceledAt;
        CanceledBy = canceledBy;
        Note = note;
    }

    /// <summary>
    /// A cancellation a trainer decides, for one of the causes theirs to choose.
    /// </summary>
    /// <param name="cause">The cause the trainer chose.</param>
    /// <param name="canceledBy">The account canceling the session.</param>
    /// <param name="canceledAt">The present instant.</param>
    /// <param name="note">What the trainer wrote, if anything.</param>
    /// <returns>The cancellation, or a refusal when the cause is not one a trainer chooses.</returns>
    public static Result<SessionCancellation> Create(
        CancellationCause cause,
        UserId canceledBy,
        DateTimeOffset canceledAt,
        CancellationNote? note = null)
    {
        ArgumentNullException.ThrowIfNull(cause);
        ArgumentNullException.ThrowIfNull(canceledBy);

        return cause.IsTheTrainers
            ? Result<SessionCancellation>.Success(
                new SessionCancellation(cause, canceledAt.ToUniversalTime(), canceledBy, note))
            : Result<SessionCancellation>.Failure(TrainingSessionErrorCodes.UnknownCancellationCause,
                $"'{cause}' is a cause the system records, not one a trainer cancels for.");
    }

    /// <summary>
    /// A cancellation the domain decides by itself.
    /// </summary>
    /// <param name="cause">One of the causes only the system records.</param>
    /// <param name="canceledAt">The present instant.</param>
    /// <returns>The cancellation.</returns>
    /// <exception cref="ArgumentException">The cause is one a trainer chooses.</exception>
    public static SessionCancellation ByTheSystem(CancellationCause cause, DateTimeOffset canceledAt)
    {
        ArgumentNullException.ThrowIfNull(cause);

        if (cause.IsTheTrainers)
        {
            throw new ArgumentException($"'{cause}' is a cause a trainer chooses, not one the system records.", nameof(cause));
        }

        return new SessionCancellation(cause, canceledAt.ToUniversalTime(), canceledBy: null, note: null);
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Cause;
        yield return CanceledAt;
        yield return CanceledBy;
        yield return Note;
    }
}
