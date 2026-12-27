using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

/// <summary>
/// One member's commitment to follow a whole training session: one episode, from the seat taken to
/// the seat given back.
/// </summary>
/// <remarks>
/// <para>
/// An aggregate of its own rather than an entity of the session (ADR 0127). The session keeps the
/// count of its seats, because the last seat is the one fact two members contend for and the
/// session's version is what settles it; an enrollment keeps who took a seat, of which kind, at
/// what price, and what became of it, which outlives the session's own life — a refund or a
/// receipt reads it after the session is over.
/// </para>
/// <para>
/// What it was made of never changes: the session, the participant, the seat first taken, the agreed
/// price, the agreed title and the instant. The one exception is the participant, unlinked 31 days
/// after the operational window closes (ADR 0184). The seat held on one occurrence may change, and
/// each such change is kept (ADR 0142). Only withdrawal allows another enrollment in the same session. An exclusion
/// ends participation during the session and preserves historical seats. An administrator
/// can restore that same enrollment, keeping both decisions (ADR 0181).
/// </para>
/// </remarks>
public sealed partial class Enrollment : AggregateRoot<EnrollmentId>
{
    private readonly List<AbsenceReport> _absenceReports = [];

    /// <summary>Current advance declarations, one per occurrence.</summary>
    public IReadOnlyCollection<AbsenceReport> AbsenceReports => _absenceReports.AsReadOnly();

    private readonly List<OccurrenceSeatChange> _seatChanges = [];
    private readonly List<DeclinedOccurrence> _declinedOccurrences = [];
    private readonly List<Reprimand> _reprimands = [];
    private readonly List<CorrectedExclusion> _correctedExclusions = [];

    /// <summary>The individual reprimands recorded on this enrollment, in decision order.</summary>
    public IReadOnlyCollection<Reprimand> Reprimands => _reprimands.AsReadOnly();

    /// <summary>Exclusions that administrators have since reversed.</summary>
    public IReadOnlyCollection<CorrectedExclusion> CorrectedExclusions => _correctedExclusions.AsReadOnly();

    /// <summary>The instant this participant lost access through an exclusion, if still effective.</summary>
    public DateTimeOffset? ExcludedAt { get; private set; }

    /// <summary>The account that made the effective exclusion decision.</summary>
    public UserId? ExcludedBy { get; private set; }

    /// <summary>Attestation of the meeting and response for the current exclusion only.</summary>
    public ExclusionDocument? ExclusionDocument { get; private set; }

    /// <summary>The grounds explained at the meeting, separate from private attendance observations.</summary>
    public ExclusionMotive? ExclusionMotive { get; private set; }

    /// <summary>
    /// The session the participant follows, whole: an enrollment is never for one occurrence.
    /// </summary>
    public TrainingSessionId TrainingSessionId { get; private set; }

    /// <summary>
    /// The member who enrolled, named by their account (ADR 0112): a participant is not a type of
    /// its own, and their name is read from the account when it is needed.
    /// </summary>
    public UserId Participant { get; private set; }

    /// <summary>
    /// The kind of seat taken when enrolling: one in the room, or one in the remote room. It is the
    /// seat held on every occurrence the participant did not change (ADR 0142).
    /// </summary>
    public DeliveryChoice Seat { get; private set; } = null!;

    /// <summary>
    /// Every change of seat the participant made for one occurrence, oldest first: the history of
    /// the changes, and what the seat held on a given occurrence is read from.
    /// </summary>
    public IReadOnlyCollection<OccurrenceSeatChange> SeatChanges => _seatChanges.AsReadOnly();

    /// <summary>
    /// The occurrences the participant declined once they were moved, oldest first. They hold no
    /// seat for those and keep one for every other (ADR 0196).
    /// </summary>
    public IReadOnlyCollection<DeclinedOccurrence> DeclinedOccurrences => _declinedOccurrences.AsReadOnly();

    /// <summary>Whether the participant declined an occurrence, for good.</summary>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <returns>Whether they hold no seat for it any longer.</returns>
    internal bool HasDeclined(TrainingOccurrenceId trainingOccurrenceId)
        => _declinedOccurrences.Exists(declined => declined.TrainingOccurrenceId == trainingOccurrenceId);

    /// <summary>
    /// What the session cost when the participant enrolled, frozen here: every refund is computed
    /// from it, whatever the session costs later (ADR 0124).
    /// </summary>
    public Price AgreedPrice { get; private set; } = null!;

    /// <summary>
    /// What the training was called when the participant enrolled, kept here: their history names
    /// what they enrolled in whatever the Catalog calls the training later, and once it is gone
    /// (ADR 0185). Absent on an enrollment taken before titles were kept, and when the Catalog
    /// stated none.
    /// </summary>
    public AgreedTitle? AgreedTitle { get; private set; }

    /// <summary>
    /// What the participant declared about the training's prerequisites when they took this seat
    /// (ADR 0203). Absent on an enrollment taken before declarations were asked for, when the
    /// training stated no prerequisites, and once the participant is unlinked.
    /// </summary>
    public PrerequisitesDeclaration? PrerequisitesDeclaration { get; private set; }

    /// <summary>The transfer that started this enrollment, shared with the previous enrollment.</summary>
    public EnrollmentTransferId? IncomingTransferId { get; private set; }

    /// <summary>The transfer that ended this enrollment, shared with the next enrollment.</summary>
    public EnrollmentTransferId? OutgoingTransferId { get; private set; }

    /// <summary>
    /// Whether the participant reached this session by a transfer made once a withdrawal from the
    /// one they left was no longer refunded. Withdrawing from this one is then not refunded either,
    /// however early, and neither is the next one they transfer to (ADR 0227).
    /// </summary>
    public bool RefundLostByTransfer { get; private set; }

    /// <summary>Record which withdrawal and fresh enrollment belong together.</summary>
    /// <param name="replacement">The enrollment that takes this one's place.</param>
    /// <param name="pastRefundDeadline">Whether a withdrawal from this session was no longer refunded.</param>
    internal Result LinkTransferTo(Enrollment replacement, bool pastRefundDeadline)
    {
        OutgoingTransferId = EnrollmentTransferId.Generate();
        replacement.IncomingTransferId = OutgoingTransferId;
        replacement.RefundLostByTransfer = RefundLostByTransfer || pastRefundDeadline;
        return Result.Success();
    }

    /// <summary>
    /// When the participant enrolled.
    /// </summary>
    public DateTimeOffset EnrolledAt { get; private set; }

    /// <summary>
    /// Where the enrollment stands.
    /// </summary>
    public EnrollmentStatus Status { get; private set; } = EnrollmentStatus.Confirmed;

    /// <summary>
    /// When the participant gave the seat back, present if and only if the enrollment is
    /// <see cref="EnrollmentStatus.Withdrawn"/>.
    /// </summary>
    public DateTimeOffset? WithdrawnAt { get; private set; }

    /// <summary>
    /// Whether the withdrawal gave the participant a refund, settled when they withdrew: a class
    /// moved or a session canceled afterward changes nothing (ADR 0227). False on an enrollment
    /// that was not withdrawn, and on one withdrawn before withdrawals were refunded.
    /// </summary>
    public bool WithdrawnWithRefund { get; private set; }

    /// <summary>
    /// The full agreed price owed on a withdrawal made in time, including VAT, or
    /// <see langword="null"/> when none is owed. Payment is separate (FIN-26).
    /// </summary>
    public Price? WithdrawalRefundDue => WithdrawnWithRefund ? AgreedPrice : null;

    /// <summary>
    /// How long before the first class a withdrawal is still refunded: exactly seven times
    /// 24 hours, that instant included, whatever the clocks do in between (ADR 0227).
    /// </summary>
    public static readonly TimeSpan RefundNotice = TimeSpan.FromDays(7);

    /// <summary>
    /// The last instant a withdrawal is refunded, counted from the first class that has a date.
    /// The withdrawal and the reads that promise its refund ask here.
    /// </summary>
    /// <param name="firstScheduledStart">The earliest start still scheduled, or null while every class awaits a new date.</param>
    /// <returns>The refund deadline, or null while none can be counted.</returns>
    public static DateTimeOffset? RefundDeadlineOf(DateTimeOffset? firstScheduledStart) => firstScheduledStart - RefundNotice;

    /// <summary>
    /// Whether a withdrawal at this instant is early enough to be refunded. While every class awaits
    /// a new date no deadline can be counted, and it is (ADR 0227).
    /// </summary>
    /// <param name="firstScheduledStart">The earliest start still scheduled, or null while every class awaits a new date.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Whether the refund deadline is still ahead, is now, or cannot be counted.</returns>
    public static bool IsBeforeRefundDeadline(DateTimeOffset? firstScheduledStart, DateTimeOffset now)
        => RefundDeadlineOf(firstScheduledStart) is not { } deadline || now <= deadline;

    /// <summary>When the participant permanently stopped attending after teaching began.</summary>
    public DateTimeOffset? LeftAt { get; private set; }

    /// <summary>
    /// When the session was canceled, present if and only if the enrollment is
    /// <see cref="EnrollmentStatus.Canceled"/>: the session's own instant, so every enrollment it
    /// ended says the same.
    /// </summary>
    public DateTimeOffset? CanceledAt { get; private set; }

    /// <summary>When the trainer refused this enrollment, even after its motive expires.</summary>
    public DateTimeOffset? RefusedAt { get; private set; }

    /// <summary>The trainer's confidential reason until cleanup removes it.</summary>
    public ConductMotive? RefusalMotive { get; private set; }

    /// <summary>The full agreed price owed on refusal, including VAT. Payment is separate (FIN-23).</summary>
    public Price? RefusalRefundDue => Status == EnrollmentStatus.Refused ? AgreedPrice : null;

    /// <summary>
    /// The practical needs the participant agreed to share for this session, or
    /// <see langword="null"/> when they share none. Only a confirmed enrollment holds one, and it
    /// is deleted rather than flagged (ADR 0202).
    /// </summary>
    public AccommodationRequest? AccommodationRequest { get; private set; }

    private Enrollment(EnrollmentId id, TrainingSessionId trainingSessionId, UserId participant, DateTimeOffset enrolledAt)
        : base(id)
    {
        TrainingSessionId = trainingSessionId;
        Participant = participant;
        EnrolledAt = enrolledAt;
    }

    /// <summary>
    /// Starts an enrollment for a seat the session has just given.
    /// </summary>
    /// <remarks>
    /// Internal, like every change that concerns a session's seats: the only public path is
    /// <see cref="EnrollmentDomainService.EnrollAsync"/>, which takes the seat first. It announces
    /// the new participant, whom the trainer is told of and who is sent a confirmation (ADR 0136).
    /// The agreed title is set here and by nothing else, as the agreed price is (ADR 0185). So is
    /// the declaration about the prerequisites, which only its participant made (ADR 0203).
    /// </remarks>
    internal static Enrollment Start(
        EnrollmentId id,
        TrainingSessionId trainingSessionId,
        UserId participant,
        DeliveryChoice seat,
        Price agreedPrice,
        AgreedTitle? agreedTitle,
        PrerequisitesDeclaration? prerequisitesDeclaration,
        DateTimeOffset now)
    {
        var enrollment = new Enrollment(id, trainingSessionId, participant, now)
        {
            Seat = seat,
            AgreedPrice = agreedPrice,
            AgreedTitle = agreedTitle,
            PrerequisitesDeclaration = prerequisitesDeclaration
        };

        enrollment.AddDomainEvent(new ParticipantEnrolledDomainEvent(id, trainingSessionId, participant, seat));

        return enrollment;
    }

    /// <summary>
    /// Shares the participant's practical needs with whoever organizes and teaches the session,
    /// in place of any request made before.
    /// </summary>
    /// <remarks>
    /// A change is a new request with a consent of its own, and nothing is kept of the previous one.
    /// No event is raised: a need leaves this enrollment through no notice, fact or history (ADR 0202).
    /// </remarks>
    /// <param name="session">The session the enrollment is for.</param>
    /// <param name="request">The needs and the consent that covers them.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal when the enrollment holds no seat any longer or its participant has no
    /// class left to attend.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public Result RequestAccommodations(TrainingSession session, AccommodationRequest request, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        if (TrainingSessionId != session.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(session));
        }

        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        if (session.Status != TrainingSessionStatus.Published
            || !session.Occurrences.Any(day => AccommodationRequest.MayConcern(day, now)
                && !new EnrollmentHasDeclinedOrIsOnBreakForSpecification(day.Id).IsSatisfiedBy(this)))
        {
            return Result.Failure(EnrollmentErrorCodes.NothingToAccommodate,
                "You have no class left to attend in this session, so there is nothing left to arrange.");
        }

        AccommodationRequest = request;

        return Result.Success();
    }

    /// <summary>
    /// Deletes the accommodation request: withdrawn by the participant, or no longer needed because
    /// the session is completed or the account erased.
    /// </summary>
    /// <remarks>
    /// Nothing refuses it, whatever the state of the enrollment or its session, and nothing is left
    /// behind that says a request existed (ADR 0202).
    /// </remarks>
    /// <returns>Success, also when there was no request.</returns>
    public Result DeleteAccommodationRequest()
    {
        AccommodationRequest = null;

        return Result.Success();
    }

    // Every road out of a confirmed enrollment passes here, so none leaves a request behind.
    private void End(EnrollmentStatus status)
    {
        Status = status;
        AccommodationRequest = null;
    }

    /// <summary>Ends participation once the session has released the remaining seats.</summary>
    internal Result Leave(DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        End(EnrollmentStatus.Left);
        LeftAt = now.ToUniversalTime();
        AddDomainEvent(new ParticipantLeftDomainEvent(Id, TrainingSessionId, Participant));
        AddDomainEvent(new EnrollmentEndedDomainEvent(Id));
        return Result.Success();
    }

    /// <summary>
    /// Records that the participant gave the seat back.
    /// </summary>
    /// <remarks>
    /// Internal, for <see cref="EnrollmentDomainService"/> alone, which gives the seat back to the
    /// session in the same change. Only a participant's own choice is announced (ADR 0136): a seat
    /// given back for an erased account is not something the participant did.
    /// </remarks>
    /// <param name="now">The present instant.</param>
    /// <param name="byItsParticipant">Whether the participant chose it.</param>
    /// <param name="withRefund">Whether the agreed price is owed back, which only the session's dates tell.</param>
    internal Result Withdraw(DateTimeOffset now, bool byItsParticipant, bool withRefund)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        End(EnrollmentStatus.Withdrawn);
        WithdrawnAt = now;
        WithdrawnWithRefund = withRefund;

        if (byItsParticipant)
        {
            AddDomainEvent(new ParticipantWithdrewDomainEvent(Id, TrainingSessionId, Participant, Seat));
            AddDomainEvent(new EnrollmentEndedDomainEvent(Id));
        }

        return Result.Success();
    }

    internal Result RecordReprimand(ReprimandSeverity severity, UserId author, DateTimeOffset now,
        DisciplinaryJustification justification)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        return Reprimand.Create(severity, author, now, justification).Match(
            reprimand =>
            {
                _reprimands.Add(reprimand);
                return Result.Success();
            },
            Result.Failure);
    }

    internal Result CorrectReprimand(int index, UserId administrator, DateTimeOffset now, DisciplinaryJustification justification)
    {
        if (index < 0 || index >= _reprimands.Count || _reprimands[index].CorrectedAt is not null)
        {
            return Result.Failure(EnrollmentErrorCodes.InvalidReprimand, "Choose a reprimand that has not already been corrected.");
        }

        var original = _reprimands[index];
        return Reprimand.Create(original.Severity, original.RecordedBy, original.RecordedAt, original.Justification,
            administrator, now, justification).Match(
            corrected =>
            {
                _reprimands[index] = corrected;
                return Result.Success();
            },
            Result.Failure);
    }

    internal Result RecordExclusionDocument(HandoverStep step, UserId author, DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Excluded || ExcludedAt is null || now < ExcludedAt)
        {
            return Result.Failure(EnrollmentErrorCodes.NotExcluded, "An exclusion must precede its handover.");
        }

        var documentResult = ExclusionDocument is null
            ? ExclusionDocument.Create(step, author, now)
            : ExclusionDocument.RecordResponse(step, author, now);
        return documentResult.Match(
            document =>
            {
                ExclusionDocument = document;
                return Result.Success();
            },
            Result.Failure);
    }

    internal Result Exclude(ExclusionMotive motive, UserId author, DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        if (!motive.PermitsImmediateExclusion && !Reprimand.IsThresholdMet(_reprimands, now))
        {
            return Result.Failure(EnrollmentErrorCodes.ReprimandsRequired,
                "The recorded reprimands do not yet permit exclusion on these grounds.");
        }

        ExcludedAt = now.ToUniversalTime();
        ExcludedBy = author;
        ExclusionMotive = motive;
        End(EnrollmentStatus.Excluded);
        AddDomainEvent(new EnrollmentEndedDomainEvent(Id));
        return Result.Success();
    }

    internal Result Reinstate(UserId administrator, DateTimeOffset now, DisciplinaryJustification justification,
        DateTimeOffset? canceledAt)
    {
        if (Status != EnrollmentStatus.Excluded || ExcludedAt is null || ExcludedBy is null || ExclusionMotive is null)
        {
            return Result.Failure(EnrollmentErrorCodes.NotExcluded, "Only an excluded enrollment can be reinstated.");
        }

        return CorrectedExclusion.Create(ExcludedBy, ExcludedAt.Value, ExclusionMotive, administrator, now,
            justification, ExclusionDocument).Match(
            correction =>
            {
                _correctedExclusions.Add(correction);
                ExcludedBy = null;
                ExcludedAt = null;
                ExclusionMotive = null;
                ExclusionDocument = null;
                CanceledAt = canceledAt;
                Status = canceledAt is null ? EnrollmentStatus.Confirmed : EnrollmentStatus.Canceled;
                return Result.Success();
            },
            Result.Failure);
    }

    /// <summary>Ends the enrollment after the domain service has returned its seat.</summary>
    internal Result Refuse(ConductMotive motive, TrainerId trainerId, TrainingId trainingId, DateTimeOffset now)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        End(EnrollmentStatus.Refused);
        RefusedAt = now;
        RefusalMotive = motive;
        AddDomainEvent(new EnrollmentRefusedDomainEvent(Id, TrainingSessionId, Participant, trainerId, trainingId));
        AddDomainEvent(new EnrollmentEndedDomainEvent(Id));

        return Result.Success();
    }

    /// <summary>
    /// Sever the account link 31 days after the operational window closes (RET-04, ADR 0184).
    /// The required participant key becomes unique to this episode, even across repeated
    /// enrollments. No account is created and no mapping to the former account is kept.
    /// Before that instant, or with no known end, nothing changes.
    /// </summary>
    public Result UnlinkExpiredParticipant(DateTimeOffset? endedAt, DateTimeOffset now)
    {
        if (endedAt is null || !ParticipantRetention.UnlinkingDue(endedAt.Value, now))
        {
            return Result.Success();
        }

        Participant = UserId.Create(Id.Value);
        IncomingTransferId = null;
        OutgoingTransferId = null;
        RefusalMotive = null;
        ExclusionMotive = null;
        ExclusionDocument = null;
        ExcludedBy = null;
        PrerequisitesDeclaration = null;
        AccommodationRequest = null;
        _absenceReports.Clear();
        _participationBreaks.Clear();
        _reprimands.Clear();
        _correctedExclusions.Clear();

        return Result.Success();
    }

    /// <summary>Forget the expired reason while keeping the refusal and the agreed price.</summary>
    public Result RemoveExpiredRefusalMotive(DateTimeOffset now)
    {
        if (RefusedAt is { } refusedAt && ParticipantRetention.RefusalExpired(refusedAt, now))
        {
            RefusalMotive = null;
        }

        return Result.Success();
    }

    /// <summary>
    /// Records that the participant follows one occurrence from the other kind of seat.
    /// </summary>
    /// <remarks>
    /// Internal, for <see cref="EnrollmentDomainService.ChangeSeat"/> alone, which has moved the seat
    /// on the session's occurrence first. A recorded change is announced, so the trainer is told and
    /// the participant is sent a confirmation (ADR 0143). Asking for the seat already held records
    /// nothing and announces nothing.
    /// </remarks>
    internal Result ChangeSeat(TrainingOccurrenceId trainingOccurrenceId, DeliveryChoice seat, DateTimeOffset now)
    {
        var held = SeatOn(trainingOccurrenceId);

        return EnsureTheOccurrenceIsHeld(trainingOccurrenceId).Bind(() => EnsureItIsAttended(trainingOccurrenceId)).Bind(() => held == seat
            ? Result.Success()
            : OccurrenceSeatChange.Create(trainingOccurrenceId, held, seat, now).Match(
                change =>
                {
                    _seatChanges.Add(change);
                    AddDomainEvent(new ParticipantChangedSeatDomainEvent(Id, TrainingSessionId, Participant, change));

                    return Result.Success();
                },
                Result.Failure));
    }

    /// <summary>
    /// The seat held on one occurrence: the last one chosen for it, or the seat taken when enrolling.
    /// </summary>
    internal DeliveryChoice SeatOn(TrainingOccurrenceId trainingOccurrenceId)
        => OccurrenceSeatChange.SeatOn(_seatChanges, trainingOccurrenceId, Seat);

    /// <summary>The seat to give back for one occurrence, or none once it was declined.</summary>
    internal DeliveryChoice? SeatStillHeldOn(TrainingOccurrenceId trainingOccurrenceId)
        => HasDeclined(trainingOccurrenceId) ? null : SeatOn(trainingOccurrenceId);

    /// <summary>
    /// Records that the participant declined an occurrence moved since they enrolled.
    /// </summary>
    /// <remarks>
    /// Internal, for <see cref="EnrollmentDomainService.DeclineOccurrence"/> alone, which has given
    /// the seat back first. An absence reported for that occurrence goes with the seat: nobody
    /// expects its holder there any longer.
    /// </remarks>
    /// <param name="declined">The occurrence, the start declined and when.</param>
    /// <returns>Success, or a refusal when the enrollment holds no seat or none for that occurrence.</returns>
    internal Result DeclineOccurrence(DeclinedOccurrence declined)
        => EnsureTheOccurrenceIsHeld(declined.TrainingOccurrenceId).Tap(() =>
        {
            _declinedOccurrences.Add(declined);
            _absenceReports.RemoveAll(report => report.TrainingOccurrenceId == declined.TrainingOccurrenceId);
            AddDomainEvent(new ParticipantDeclinedOccurrenceDomainEvent(Id, TrainingSessionId, Participant, declined));
        });

    /// <summary>Refuses an enrollment that holds no seat at all, or none for that occurrence.</summary>
    internal Result EnsureTheOccurrenceIsHeld(TrainingOccurrenceId trainingOccurrenceId)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        return HasDeclined(trainingOccurrenceId) ? AlreadyDeclined() : Result.Success();
    }

    private static Result AlreadyDeclined()
        => Result.Failure(EnrollmentErrorCodes.OccurrenceDeclined, "You already declined this class. Your seat for it was given back.");

    /// <summary>
    /// Records that the session was canceled while the participant held a seat in it.
    /// </summary>
    /// <remarks>
    /// Internal, for <see cref="EnrollmentDomainService.CancelWithItsSession"/> alone, which has
    /// checked that the session is canceled.
    /// </remarks>
    internal Result CancelWithItsSession(DateTimeOffset canceledAt)
    {
        if (Status != EnrollmentStatus.Confirmed)
        {
            return NotActive();
        }

        End(EnrollmentStatus.Canceled);
        CanceledAt = canceledAt;
        AddDomainEvent(new EnrollmentEndedDomainEvent(Id));

        return Result.Success();
    }

    /// <summary>
    /// The refusal of a change asked of an enrollment that no longer holds a seat.
    /// </summary>
    internal static Result NotActive()
        => Result.Failure(EnrollmentErrorCodes.NotActive, "This enrollment no longer holds a seat.");

    /// <summary>Whether the participant reported, before one class began, that they would miss it (ATT-29).</summary>
    /// <param name="occurrenceId">The class.</param>
    /// <returns>Whether their report still stands. What administration decided about it plays no part.</returns>
    internal bool HasReportedAbsenceFrom(TrainingOccurrenceId occurrenceId)
        => _absenceReports.Exists(report => report.TrainingOccurrenceId == occurrenceId);

    /// <summary>Report an absence, or retract it by supplying no request, before the first actual start.</summary>
    public Result ChangeAbsence(TrainingSession session, TrainingOccurrenceId occurrenceId, UserId participant,
        bool? requestJustification, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        var day = session.Occurrences.SingleOrDefault(item => item.Id == occurrenceId);
        if (Participant != participant || TrainingSessionId != session.Id || Status != EnrollmentStatus.Confirmed
            || session.Status != TrainingSessionStatus.Published || day is null || day.AwaitsNewDate
            || new EnrollmentHasDeclinedOrIsOnBreakForSpecification(occurrenceId).IsSatisfiedBy(this) || now >= day.FirstStart)
        {
            return InvalidAbsence();
        }

        var current = _absenceReports.Find(item => item.TrainingOccurrenceId == occurrenceId);
        if (requestJustification is null)
        {
            if (current is null)
            {
                return InvalidAbsence();
            }

            _absenceReports.Remove(current);
            return Result.Success();
        }

        if (current is not null)
        {
            return InvalidAbsence();
        }

        return AbsenceReport.Create(occurrenceId, now, requestJustification.Value).Match(
            report =>
            {
                _absenceReports.Add(report);
                return Result.Success();
            }, Result.Failure);
    }

    /// <summary>Decide the pending request the administrator actually saw.</summary>
    public Result ReviewAbsence(TrainingSession session, TrainingOccurrenceId occurrenceId, UserId administrator,
        DateTimeOffset reportedAt, bool accepted, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        var day = session.Occurrences.SingleOrDefault(item => item.Id == occurrenceId);
        var index = _absenceReports.FindIndex(item => item.TrainingOccurrenceId == occurrenceId);
        if (TrainingSessionId != session.Id || Status != EnrollmentStatus.Confirmed || index < 0
            || (session.Status != TrainingSessionStatus.Published && session.Status != TrainingSessionStatus.Completed)
            || day is null || day.AwaitsNewDate
            || _absenceReports[index].ReportedAt != reportedAt || !_absenceReports[index].CanReview(day.Schedule.EndsAt, now))
        {
            return InvalidAbsence();
        }

        return AbsenceReport.Create(occurrenceId, reportedAt, true, administrator, now, accepted).Match(
            report =>
            {
                _absenceReports[index] = report;
                return Result.Success();
            }, Result.Failure);
    }

    private static Result InvalidAbsence()
        => Result.Failure(EnrollmentErrorCodes.InvalidAbsence, "The absence report or its review cannot be changed.");

    /// <summary>The last first-class schedule for which an invitation was staged.</summary>
    public FirstScheduleId? InvitedScheduleId { get; private set; }

    /// <summary>The first-class schedule the participant last accepted.</summary>
    public FirstScheduleId? ReconfirmedScheduleId { get; private set; }

    /// <summary>Records the invitation in the same commit as its outbox fact.</summary>
    public Result InviteToReconfirm(FirstScheduleId scheduleId)
    {
        ArgumentNullException.ThrowIfNull(scheduleId);
        if (Status != EnrollmentStatus.Confirmed || InvitedScheduleId == scheduleId || ReconfirmedScheduleId == scheduleId)
        {
            return ReconfirmationUnavailable();
        }

        InvitedScheduleId = scheduleId;
        return Result.Success();
    }

    internal Result Reconfirm(FirstScheduleId scheduleId)
    {
        ReconfirmedScheduleId = scheduleId;
        return Result.Success();
    }

    internal static Result ReconfirmationUnavailable() =>
        Result.Failure(EnrollmentErrorCodes.ReconfirmationUnavailable,
            "You can no longer reconfirm this schedule. Review your enrollment.");
}
