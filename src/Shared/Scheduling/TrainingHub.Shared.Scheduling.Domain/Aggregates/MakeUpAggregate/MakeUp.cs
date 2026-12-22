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
/// session: its place for that date moves with the booking or not at all.
/// </para>
/// </remarks>
public sealed class MakeUp : AggregateRoot<MakeUpId>
{
    /// <summary>How long after the missed class a make-up class may still start, that instant included.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(90);

    /// <summary>How long a participant has to confirm a proposal, unless its class starts sooner.</summary>
    public static readonly TimeSpan ConfirmationDelay = TimeSpan.FromHours(24);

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

    /// <summary>When the proposal expires, that instant excluded, or <see langword="null"/> outside a proposal.</summary>
    public DateTimeOffset? ConfirmBy { get; private set; }

    /// <summary>The seat held for that class, or <see langword="null"/> while none is.</summary>
    public DeliveryChoice? Seat { get; private set; }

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
        DateTimeOffset now)
    {
        var makeUp = new MakeUp(id, enrollmentId, trainingId, missed.TrainingSessionId, missed.TrainingOccurrenceId)
        {
            MissedStart = missed.Schedule.StartsAt.ToUniversalTime(),
            Host = wish,
            RequestedAt = now.ToUniversalTime()
        };

        return makeUp.Announce(MakeUpStep.Requested).Match(() => Result<MakeUp>.Success(makeUp), Result<MakeUp>.Failure);
    }

    internal Result Propose(HostClass host, DateTimeOffset now)
        => EnsureItAwaitsTheTrainer(now).Bind(() =>
        {
            PlaceLostAt = null;
            Designate(host, now);

            return Announce(MakeUpStep.Proposed);
        });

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
        ConfirmBy = null;

        return Announce(MakeUpStep.Booked);
    }

    internal Result Cancel(DateTimeOffset now)
    {
        // Nobody was asked for anything yet: the trainer simply stops reading the request.
        var wasDesignated = Status != MakeUpStatus.Requested;

        return End(MakeUpStatus.Canceled, now).Bind(() => wasDesignated ? Announce(MakeUpStep.Canceled) : Result.Success());
    }

    // The class moved. Its new start needs a new answer, unless the ninety days no longer reach it.
    internal Result Move(DateTimeOffset newStart, DateTimeOffset now)
    {
        if (newStart > ClosesAt)
        {
            return Reopen(now);
        }

        LoseThePlace(now);
        Designate(Host!.MovedTo(newStart), now);

        return Announce(MakeUpStep.Moved);
    }

    // The class designated is lost, and stays named so that the participant reads which one it was.
    internal Result Reopen(DateTimeOffset now)
    {
        LoseThePlace(now);
        Status = MakeUpStatus.Requested;
        ConfirmBy = null;
        ReopenedAt = now.ToUniversalTime();

        return Announce(MakeUpStep.Reopened);
    }

    internal Result Close(DateTimeOffset now) => End(MakeUpStatus.Closed, now);

    internal Result FindMissed(DateTimeOffset now) => End(MakeUpStatus.Missed, now);

    internal static Result AlreadyAnswered()
        => Result.Failure(MakeUpErrorCodes.Changed, "This request changed or was already answered. Review it again.");

    private Result EnsureItAwaitsTheTrainer(DateTimeOffset now)
        => Status.At(ConfirmBy, ClosesAt, now) == MakeUpStatus.Requested ? Result.Success() : AlreadyAnswered();

    private void Designate(HostClass host, DateTimeOffset now)
    {
        Status = MakeUpStatus.Proposed;
        Host = host;
        ReopenedAt = null;
        var deadline = now + ConfirmationDelay;
        ConfirmBy = (deadline < host.StartsAt ? deadline : host.StartsAt).ToUniversalTime();
    }

    private void LoseThePlace(DateTimeOffset now)
    {
        PlaceLostAt = BookedAt is null ? PlaceLostAt : now.ToUniversalTime();
        Seat = null;
        BookedAt = null;
    }

    private Result End(MakeUpStatus status, DateTimeOffset now)
    {
        Status = status;
        ConfirmBy = null;
        EndedAt = now.ToUniversalTime();

        return Result.Success();
    }

    // Never refused: a class designated starts within the window, and its proposal expires by that start.
    private Result Announce(MakeUpStep step)
        => MakeUpDates.Create(MissedStart, ConfirmBy).Match(
            dates =>
            {
                AddDomainEvent(new MakeUpChangedDomainEvent(Id, EnrollmentId, TrainingId, MissedSessionId, Host, dates, step));

                return Result.Success();
            },
            Result.Failure);
}
