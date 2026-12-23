using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;

/// <summary>
/// One participant's request to catch up on one class they missed, in one class of another session of
/// the same training (ADR 0200).
/// </summary>
/// <remarks>
/// <para>
/// It names the enrollment marked absent, never the participant: whatever the enrollment forgets, the
/// make-up forgets with it (ADR 0184). The absence itself stays on its own sheet, and whether the
/// make-up was attended is read from the sheet of the class that hosted it.
/// </para>
/// <para>
/// Every behavior is reached through <see cref="EnrollmentDomainService"/>, which holds the host
/// session: the place it keeps for that date is taken, moved and given back with the make-up or not at
/// all, from the proposal on (ADR 0211).
/// </para>
/// </remarks>
public sealed class MakeUp : AggregateRoot<MakeUpId>
{
    /// <summary>How long after the missed class a make-up class may still start, that instant included.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(90);

    /// <summary>How long a place is held for the participant to answer, unless its class starts sooner.</summary>
    public static readonly TimeSpan ConfirmationDelay = TimeSpan.FromDays(3);

    /// <summary>The enrollment marked absent.</summary>
    public EnrollmentId EnrollmentId { get; private set; }

    /// <summary>The training of the missed class and of the class that replaces it.</summary>
    public TrainingId TrainingId { get; private set; }

    /// <summary>The session the class was missed in.</summary>
    public TrainingSessionId MissedSessionId { get; private set; }

    /// <summary>The missed class.</summary>
    public TrainingOccurrenceId MissedOccurrenceId { get; private set; }

    /// <summary>When the missed class started, which opens the ninety days.</summary>
    public DateTimeOffset MissedStart { get; private set; }

    /// <summary>What became of the request, before the passage of time is read into it.</summary>
    public MakeUpStatus Status { get; private set; } = MakeUpStatus.Requested;

    /// <summary>
    /// The class the participant wishes for while the request is open, the one the trainer designated
    /// afterward, or the one lost when <see cref="ReopenedAt"/> is set.
    /// </summary>
    public HostClass? Host { get; private set; }

    /// <summary>
    /// When the proposal expires, that instant excluded. An open request keeps it once nobody answered in time,
    /// and it is <see langword="null"/> otherwise.
    /// </summary>
    public DateTimeOffset? ConfirmBy { get; private set; }

    /// <summary>The seat held for that class while the participant answers or once they did, or <see langword="null"/> while none is.</summary>
    public DeliveryChoice? Seat { get; private set; }

    /// <summary>What this absence has used of its three proposals, those of the earlier requests included.</summary>
    public SpentProposals SpentProposals { get; private set; } = SpentProposals.None;

    /// <summary>When the trainer last moved the class proposed, or <see langword="null"/> once the participant answered.</summary>
    public DateTimeOffset? MovedAt { get; private set; }

    /// <summary>When the participant asked.</summary>
    public DateTimeOffset RequestedAt { get; private set; }

    /// <summary>When the participant confirmed the class they hold a place for.</summary>
    public DateTimeOffset? BookedAt { get; private set; }

    /// <summary>
    /// When the participant lost the place they had confirmed for the class named, or <see langword="null"/> when they
    /// never held one there. A calendar file downloaded earlier still shows that class (CAL-16).
    /// </summary>
    public DateTimeOffset? PlaceLostAt { get; private set; }

    /// <summary>When the class designated was lost and the request opened again.</summary>
    public DateTimeOffset? ReopenedAt { get; private set; }

    /// <summary>When the request was refused, canceled, closed or found missed.</summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>The last start a make-up class may have.</summary>
    public DateTimeOffset ClosesAt => MissedStart + Window;

    // The participant answers a class the trainer designated. One the trainer moved since asks nothing
    // of the three proposals (ENR-103), nor does one from before places were held.
    private bool AnAnswerCounts => Seat is not null && MovedAt is null;

    private MakeUp(MakeUpId id, EnrollmentId enrollmentId, TrainingId trainingId, TrainingSessionId missedSessionId,
        TrainingOccurrenceId missedOccurrenceId) : base(id)
    {
        EnrollmentId = enrollmentId;
        TrainingId = trainingId;
        MissedSessionId = missedSessionId;
        MissedOccurrenceId = missedOccurrenceId;
    }

    internal static Result<MakeUp> Request(
        MakeUpId id,
        EnrollmentId enrollmentId,
        TrainingId trainingId,
        AttendanceSheet missed,
        HostClass? wish,
        SpentProposals spent,
        DateTimeOffset now)
    {
        var makeUp = new MakeUp(id, enrollmentId, trainingId, missed.TrainingSessionId, missed.TrainingOccurrenceId)
        {
            MissedStart = missed.Schedule.StartsAt.ToUniversalTime(),
            Host = wish,
            SpentProposals = spent,
            RequestedAt = now.ToUniversalTime()
        };

        return makeUp.Announce(MakeUpStep.Requested).Match(() => Result<MakeUp>.Success(makeUp), Result<MakeUp>.Failure);
    }

    internal bool HasLapsed(DateTimeOffset now) => Status.HasLapsed(ConfirmBy, now);

    // A class left without a date or a trainer could not be confirmed, so its silence costs nothing.
    internal bool SilenceCounts(TrainingSession? host, DateTimeOffset now)
        => HasLapsed(now) && AnAnswerCounts && host?.CouldWelcomeAt(Host!.TrainingOccurrenceId, ConfirmBy!.Value) == true;

    /// <summary>What the absence has used once the class booked was given without the participant.</summary>
    public SpentProposals SpentOnceMissed => SpentProposals.WithOneMore();

    // A request open again has a proposal left: the third one that lapses closes it, which its trainer reads as such.
    internal Result EnsureItAwaitsTheTrainer(DateTimeOffset now)
        => Status == MakeUpStatus.Requested && now < ClosesAt ? Result.Success()
            : Status == MakeUpStatus.Closed ? EnsureAProposalIsLeft(SpentProposals).Bind(AlreadyAnswered)
            : AlreadyAnswered();

    internal static Result EnsureAProposalIsLeft(SpentProposals spent)
        => spent.Left > 0
            ? Result.Success()
            : Result.Failure(MakeUpErrorCodes.NoProposalLeft, "The three make-up proposals of this absence have been used.");

    // The place is already taken in the host session, for as long as this proposal stands.
    internal Result Propose(HostClass host, DeliveryChoice seat, DateTimeOffset now)
    {
        PlaceLostAt = null;
        MovedAt = null;
        Seat = seat;
        Designate(host, now);

        return Announce(MakeUpStep.Proposed);
    }

    // Nobody answered. The deadline stays, so that both sides read why the request is open again. The
    // third proposal leaves nothing to ask for.
    internal Result Lapse(TrainingSession? host, DateTimeOffset now)
    {
        SpentProposals = SpentProposals.At(this, host, now);
        Seat = null;
        MovedAt = null;
        Status = SpentProposals.Left > 0 ? MakeUpStatus.Requested : MakeUpStatus.Closed;
        EndedAt = SpentProposals.Left > 0 ? null : ConfirmBy;

        return Result.Success();
    }

    internal Result Refuse(DateTimeOffset now)
        => EnsureItAwaitsTheTrainer(now)
            .Bind(() => End(MakeUpStatus.Refused, now))
            .Bind(() => Announce(MakeUpStep.Refused));

    // The participant answers the class and the start they read.
    internal Result EnsureItMayBeConfirmed(TrainingOccurrence occurrence, DateTimeOffset expectedStart, DateTimeOffset now)
    {
        if (Status != MakeUpStatus.Proposed)
        {
            return AlreadyAnswered();
        }

        if (now >= ConfirmBy)
        {
            return Result.Failure(MakeUpErrorCodes.ProposalExpired,
                "The time to confirm this class has passed. The trainer can propose it again.");
        }

        return Host!.StartsAt == expectedStart && occurrence.Schedule.StartsAt == expectedStart
            ? Result.Success()
            : Result.Failure(MakeUpErrorCodes.Changed, "The date of this class changed since you read it. Review it before confirming.");
    }

    internal Result Book(DeliveryChoice seat, DateTimeOffset now)
    {
        Status = MakeUpStatus.Booked;
        Seat = seat;
        BookedAt = now.ToUniversalTime();
        PlaceLostAt = null;
        MovedAt = null;
        ConfirmBy = null;

        return Announce(MakeUpStep.Booked);
    }

    // Whoever gives up a class that lost its date or its trainer lost it already, which costs nothing.
    internal Result Cancel(TrainingSession? host, DateTimeOffset now)
    {
        // Nobody was asked for anything yet: the trainer simply stops reading the request.
        var wasDesignated = Status != MakeUpStatus.Requested;
        SpentProposals = AnAnswerCounts && host?.IsReadyToBeTaught(Host!.TrainingOccurrenceId) == true
            ? SpentProposals.WithOneMore()
            : SpentProposals;

        return End(MakeUpStatus.Canceled, now).Bind(() => wasDesignated ? Announce(MakeUpStep.Canceled) : Result.Success());
    }

    // The class moved. Its new start needs a new answer, and the place stays held for it meanwhile.
    internal Result Move(DateTimeOffset newStart, DateTimeOffset now)
    {
        LoseTheBooking(now);
        MovedAt = now.ToUniversalTime();
        Designate(Host!.MovedTo(newStart), now);

        return Announce(MakeUpStep.Moved);
    }

    // The class designated is lost, and stays named so that the participant reads which one it was.
    internal Result Reopen(DateTimeOffset now)
    {
        LoseTheBooking(now);
        GoBackToTheTrainer(now);

        return Announce(MakeUpStep.Reopened);
    }

    // The participant enrolled in the session proposed, which can no longer host them as a guest. Nothing
    // was lost, so nobody is told by email: both sides read the open request, as after a lapse.
    internal Result GiveWayToTheirEnrollment(DateTimeOffset now)
    {
        GoBackToTheTrainer(now);

        return Result.Success();
    }

    internal Result Close(DateTimeOffset now) => End(MakeUpStatus.Closed, now);

    // Whoever confirmed the class and did not come has used it.
    internal Result FindMissed(DateTimeOffset now)
    {
        SpentProposals = SpentOnceMissed;

        return End(MakeUpStatus.Missed, now);
    }

    internal static Result AlreadyAnswered()
        => Result.Failure(MakeUpErrorCodes.Changed, "This request changed or was already answered. Review it again.");

    private void Designate(HostClass host, DateTimeOffset now)
    {
        Status = MakeUpStatus.Proposed;
        Host = host;
        ReopenedAt = null;
        var deadline = now + ConfirmationDelay;
        ConfirmBy = (deadline < host.StartsAt ? deadline : host.StartsAt).ToUniversalTime();
    }

    private void GoBackToTheTrainer(DateTimeOffset now)
    {
        Seat = null;
        MovedAt = null;
        Status = MakeUpStatus.Requested;
        ConfirmBy = null;
        ReopenedAt = now.ToUniversalTime();
    }

    private void LoseTheBooking(DateTimeOffset now)
    {
        PlaceLostAt = BookedAt is null ? PlaceLostAt : now.ToUniversalTime();
        BookedAt = null;
    }

    private Result End(MakeUpStatus status, DateTimeOffset now)
    {
        Status = status;
        ConfirmBy = null;
        MovedAt = null;
        Seat = BookedAt is null ? null : Seat;
        EndedAt = now.ToUniversalTime();

        return Result.Success();
    }

    // Never refused: a class designated starts within the window, and its proposal expires by that start.
    private Result Announce(MakeUpStep step)
        => MakeUpDates.Create(MissedStart, ConfirmBy).Match(
            dates =>
            {
                AddDomainEvent(new MakeUpChangedDomainEvent(Id, EnrollmentId, TrainingId, MissedSessionId, Host, dates, step, Seat));

                return Result.Success();
            },
            Result.Failure);
}
