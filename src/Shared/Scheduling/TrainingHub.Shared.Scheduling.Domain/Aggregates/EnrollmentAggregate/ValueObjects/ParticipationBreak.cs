using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// The occurrences a participant asked to miss while keeping their seat, and the one they come back
/// for (ADR 0199). Not a coffee break, which belongs to the hours of one occurrence.
/// </summary>
/// <remarks>
/// It names occurrences, never a range of dates: one moved past the return still belongs to the
/// break, and one the participant did not name never enters it. It is identified by when it was asked for.
/// </remarks>
public sealed class ParticipationBreak : ValueObject
{
    /// <summary>The occurrences the participant asked to miss, earliest first, as they were shown.</summary>
    public IReadOnlyList<BreakOccurrence> Occurrences { get; private init; }

    /// <summary>The occurrence they announced they would come back for, as it was shown.</summary>
    public BreakOccurrence ReturnOccurrence { get; private init; }

    /// <summary>When they asked.</summary>
    public DateTimeOffset RequestedAt { get; private init; }

    /// <summary>What the trainer answered, or <see langword="null"/> while they have not.</summary>
    public BreakDecision? Decision { get; private init; }

    /// <summary>
    /// When it stopped early: the request was taken back, the participant returned, or the
    /// enrollment ended. A break taken to its end has none.
    /// </summary>
    public DateTimeOffset? EndedAt { get; private init; }

    /// <summary>The occurrences given back to the participant, which had not begun when it stopped early.</summary>
    public IReadOnlyList<TrainingOccurrenceId> RestoredOccurrences { get; private init; }

    private ParticipationBreak(
        IReadOnlyList<BreakOccurrence> occurrences,
        BreakOccurrence returnOccurrence,
        DateTimeOffset requestedAt,
        BreakDecision? decision,
        DateTimeOffset? endedAt,
        IReadOnlyList<TrainingOccurrenceId> restoredOccurrences)
    {
        Occurrences = occurrences;
        ReturnOccurrence = returnOccurrence;
        RequestedAt = requestedAt.ToUniversalTime();
        Decision = decision;
        EndedAt = endedAt?.ToUniversalTime();
        RestoredOccurrences = restoredOccurrences;
    }

    /// <summary>Builds a break, asked for, answered or ended.</summary>
    /// <param name="occurrences">The occurrences to miss, in any order.</param>
    /// <param name="returnOccurrence">The occurrence the participant comes back for.</param>
    /// <param name="requestedAt">When they asked.</param>
    /// <param name="decision">What the trainer answered, if they have.</param>
    /// <param name="endedAt">When it stopped early, if it did.</param>
    /// <param name="restoredOccurrences">The occurrences given back then.</param>
    /// <returns>
    /// The break, or a refusal: it names no occurrence, the same one twice, no later return, or an
    /// order of events that cannot have happened.
    /// </returns>
    public static Result<ParticipationBreak> Create(
        IReadOnlyCollection<BreakOccurrence> occurrences,
        BreakOccurrence returnOccurrence,
        DateTimeOffset requestedAt,
        BreakDecision? decision = null,
        DateTimeOffset? endedAt = null,
        IReadOnlyCollection<TrainingOccurrenceId>? restoredOccurrences = null)
    {
        ArgumentNullException.ThrowIfNull(occurrences);
        ArgumentNullException.ThrowIfNull(returnOccurrence);

        BreakOccurrence[] missed = [.. occurrences.OrderBy(occurrence => occurrence.StartsAt)];
        TrainingOccurrenceId[] restored = [.. restoredOccurrences ?? []];
        var ids = missed.Select(occurrence => occurrence.TrainingOccurrenceId).ToHashSet();

        if (missed.Length == 0 || ids.Count != missed.Length || ids.Contains(returnOccurrence.TrainingOccurrenceId)
            || missed[0].StartsAt <= requestedAt || returnOccurrence.StartsAt <= missed[^1].StartsAt)
        {
            return Result<ParticipationBreak>.Failure(EnrollmentErrorCodes.InvalidBreak,
                "Choose the classes to miss and the later class you will come back for.");
        }

        var approved = decision?.Approved == true;
        if (decision?.DecidedAt < requestedAt || endedAt < (decision?.DecidedAt ?? requestedAt)
            || (endedAt.HasValue && decision is not null && !approved)
            || (restored.Length > 0 && !(approved && endedAt.HasValue)) || !restored.All(ids.Contains))
        {
            return Result<ParticipationBreak>.Failure(EnrollmentErrorCodes.InvalidBreak, "This break cannot have ended that way.");
        }

        return Result<ParticipationBreak>.Success(
            new ParticipationBreak(missed, returnOccurrence, requestedAt, decision, endedAt, restored));
    }

    /// <summary>Whether the trainer has yet to answer a request that still stands.</summary>
    public bool IsPending => Decision is null && EndedAt is null;

    /// <summary>
    /// Whether the participant is on break for an occurrence: approved, and not given back since. A
    /// request changes nothing until it is approved.
    /// </summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>Whether they miss it by agreement.</returns>
    public bool Covers(TrainingOccurrenceId trainingOccurrenceId)
        => Decision?.Approved == true
           && Occurrences.Any(occurrence => occurrence.TrainingOccurrenceId == trainingOccurrenceId)
           && !RestoredOccurrences.Contains(trainingOccurrenceId);

    /// <summary>Where it stands.</summary>
    /// <param name="yetToBegin">The occurrences of the session that have not begun.</param>
    /// <returns>Its status.</returns>
    public ParticipationBreakStatus StatusWith(IReadOnlyCollection<TrainingOccurrenceId> yetToBegin)
    {
        ArgumentNullException.ThrowIfNull(yetToBegin);

        if (Decision is null)
        {
            return EndedAt.HasValue ? ParticipationBreakStatus.Retracted
                : Occurrences.All(occurrence => yetToBegin.Contains(occurrence.TrainingOccurrenceId)) ? ParticipationBreakStatus.Requested
                : ParticipationBreakStatus.Lapsed;
        }

        if (!Decision.Approved)
        {
            return ParticipationBreakStatus.Refused;
        }

        return EndedAt is null && yetToBegin.Any(Covers) ? ParticipationBreakStatus.Approved : ParticipationBreakStatus.Ended;
    }

    /// <summary>
    /// The occurrences of a session that have not begun. One left without a trainer has not, however
    /// late, and one moved while under way has (ADR 0162).
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Their identifiers.</returns>
    public static IReadOnlyCollection<TrainingOccurrenceId> YetToBeginIn(TrainingSession session, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);

        return
        [
            .. session.Occurrences
                .Where(day => day.InterruptedStart is null && (day.NeedsReplacement || day.Schedule.StartsAt > now))
                .Select(day => day.Id)
        ];
    }

    /// <summary>The same break with the trainer's answer.</summary>
    /// <param name="decision">The answer.</param>
    /// <returns>The answered break.</returns>
    internal Result<ParticipationBreak> With(BreakDecision decision)
        => Create(Occurrences, ReturnOccurrence, RequestedAt, decision);

    /// <summary>The same break stopped early.</summary>
    /// <param name="endedAt">When it stops.</param>
    /// <param name="yetToBegin">The occurrences of the session that have not begun.</param>
    /// <returns>The ended break, which keeps the occurrences already missed.</returns>
    internal Result<ParticipationBreak> EndAt(DateTimeOffset endedAt, IReadOnlyCollection<TrainingOccurrenceId> yetToBegin)
    {
        // Two hosts need not read the same instant. Theirs never keeps an enrollment from ending.
        var last = Decision?.DecidedAt ?? RequestedAt;

        return Create(Occurrences, ReturnOccurrence, RequestedAt, Decision, endedAt < last ? last : endedAt,
            [.. yetToBegin.Where(Covers)]);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        foreach (var occurrence in Occurrences)
        {
            yield return occurrence;
        }

        yield return ReturnOccurrence;
        yield return RequestedAt;
        yield return Decision;
        yield return EndedAt;
        foreach (var restored in RestoredOccurrences)
        {
            yield return restored;
        }
    }
}
