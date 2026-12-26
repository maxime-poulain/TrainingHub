using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;

/// <summary>
/// The right of one member to answer surveys, with stars or with words: the warnings that still count against them, and
/// the suspension the third one starts (ADR 0225).
/// </summary>
/// <remarks>
/// <para>
/// It exists for a warned member alone, under the identifier of their account. Its version settles two administrators who
/// remove two answers of one member at once: only one of them can give the third warning.
/// </para>
/// <para>
/// Time alone gives the right back. What has ended may stay stored until the next cleanup, so nothing reads the warnings
/// without saying at which instant.
/// </para>
/// </remarks>
public sealed class FeedbackRight : AggregateRoot<UserId>
{
    /// <summary>How many warnings, active together, suspend the right to answer.</summary>
    public const int MostWarnings = 3;

    /// <summary>How long a suspension lasts from the third warning, whenever the earlier ones end.</summary>
    public static readonly TimeSpan SuspensionDuration = TimeSpan.FromDays(90);

    private readonly List<Warning> _warnings = [];
    private DateTimeOffset? _suspendedUntil;

    private FeedbackRight(UserId id) : base(id)
    {
    }

    /// <summary>Gives a member the first warning on record.</summary>
    /// <param name="removed">The answer of theirs an administrator just removed.</param>
    /// <returns>The right to answer, with that warning.</returns>
    public static Result<FeedbackRight> OpenWith(RemovedAnswer removed)
    {
        ArgumentNullException.ThrowIfNull(removed);
        ArgumentNullException.ThrowIfNull(removed.Author);

        var right = new FeedbackRight(removed.Author);
        return right.Warn(removed).Match(() => Result<FeedbackRight>.Success(right), Result<FeedbackRight>.Failure);
    }

    /// <summary>
    /// Counts a removal against its author. The third warning active at that instant suspends the right to answer.
    /// </summary>
    /// <remarks>
    /// A removal during a suspension costs nothing more, then or later: it gives no warning and moves neither end.
    /// </remarks>
    /// <param name="removed">The answer of this member an administrator just removed.</param>
    /// <returns>Success.</returns>
    public Result Warn(RemovedAnswer removed)
    {
        ArgumentNullException.ThrowIfNull(removed);
        if (removed.Author != Id)
        {
            throw new ArgumentException("This answer was given by somebody else.", nameof(removed));
        }

        var now = removed.RemovedAt;
        if (SuspendedUntil(this, now) is not null)
        {
            return Result.Success();
        }

        return EraseEnded(now).Bind(() => Warning.Create(removed.Ground, now).Match(
            warning =>
            {
                _warnings.Add(warning);
                if (_warnings.Count == MostWarnings)
                {
                    _suspendedUntil = warning.DecidedAt + SuspensionDuration;
                }

                return Result.Success();
            },
            Result.Failure));
    }

    /// <summary>Forgets the warnings and the suspension that have ended.</summary>
    /// <param name="now">The present instant.</param>
    /// <returns>Success.</returns>
    public Result EraseEnded(DateTimeOffset now)
    {
        _warnings.RemoveAll(warning => warning.EndsAt <= now);
        _suspendedUntil = SuspendedUntil(this, now);
        return Result.Success();
    }

    /// <summary>The warnings that count against a member.</summary>
    /// <param name="right">What is stored about them, or <see langword="null"/> for somebody never warned.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The warnings, the first to end first.</returns>
    public static IReadOnlyList<Warning> ActiveWarnings(FeedbackRight? right, DateTimeOffset now)
        => right is null ? [] : [.. right._warnings.Where(warning => now < warning.EndsAt).OrderBy(warning => warning.DecidedAt)];

    /// <summary>When a member may answer surveys again.</summary>
    /// <param name="right">What is stored about them, or <see langword="null"/> for somebody never warned.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The first instant at which answers are accepted, or <see langword="null"/> when they are already.</returns>
    public static DateTimeOffset? SuspendedUntil(FeedbackRight? right, DateTimeOffset now)
        => right?._suspendedUntil is { } end && now < end ? end : null;

    /// <summary>
    /// Whether what a removal cost its author may still count. Until it has ended, the instant of the removal is the one
    /// stored here, so a removed answer that forgot its author would still lead to them.
    /// </summary>
    /// <param name="removed">The removed answer.</param>
    /// <param name="now">The present instant.</param>
    /// <returns><see langword="true"/> until the end of the warning it may have given.</returns>
    public static bool MayCount(RemovedAnswer removed, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(removed);

        return now < removed.RemovedAt + Warning.Duration;
    }

    /// <summary>Whether something here has ended, and only waits to be erased.</summary>
    /// <param name="right">What is stored about a member.</param>
    /// <param name="now">The present instant.</param>
    /// <returns><see langword="true"/> when a cleanup has something to erase.</returns>
    public static bool HoldsWhatEnded(FeedbackRight right, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(right);

        return right._warnings.Exists(warning => warning.EndsAt <= now)
            || right._suspendedUntil != SuspendedUntil(right, now);
    }

    /// <summary>Whether nothing counts against the member any more, so that nothing has to be kept about them.</summary>
    /// <param name="right">What is stored about them.</param>
    /// <param name="now">The present instant.</param>
    /// <returns><see langword="true"/> without an active warning and without a suspension.</returns>
    public static bool IsClear(FeedbackRight right, DateTimeOffset now)
        => ActiveWarnings(right, now).Count == 0 && SuspendedUntil(right, now) is null;
}
