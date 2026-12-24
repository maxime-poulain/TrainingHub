using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// One planned delivery of a training: its occurrences, how and where it is delivered, when it can
/// be enrolled in and how many seats are taken.
/// <para>
/// The aggregate root of its own boundary: its constructor is private, its occurrences are exposed
/// read-only, and every transition goes through a behavior method that either succeeds entirely or
/// changes nothing. It accepts value objects and typed identifiers, never a raw
/// <see langword="string"/>, a number or a <see cref="Guid"/>.
/// </para>
/// </summary>
/// <remarks>
/// <para>
/// <b>What freezes, and when.</b> A draft changes freely. A published session still changes freely
/// for as long as nobody has enrolled, except for an occurrence that has begun, which an ordinary
/// edit neither moves nor removes. The first seat reserved freezes the schedule, the delivery
/// mode, the place, the enrollment period, the minimum number of participants and the price, and
/// it stays frozen even if that seat is later given back: somebody was promised these dates. The
/// room's capacity may still rise and the remote room's address may still change. From then on an
/// occurrence moves only through <see cref="RescheduleOccurrence"/>, which keeps a trace, and the
/// session ends only through <see cref="Cancel"/>. One occurrence that has not begun can be called
/// off through <see cref="CancelOccurrence"/>, and the session goes on with the others (ADR 0194).
/// </para>
/// <para>
/// <b>Time is a parameter.</b> A rule that depends on the present instant receives it: the
/// application layer reads the clock once and hands the same instant to everything it calls, so
/// the domain holds no clock and a test needs none.
/// </para>
/// <para>
/// <b>What this aggregate does not know.</b> Whether its trainer is free: one session cannot see
/// the others, so that question belongs to the trainer's calendar, a separate aggregate. Who
/// enrolled: it counts seats, and the enrollments are their own aggregate.
/// </para>
/// <para>
/// <b>What it does not change alone.</b> Every behavior that changes what its trainer is committed
/// to — planning, moving, removing or rescheduling an occurrence, canceling or discarding the
/// session — is internal, and is reached through <see cref="TrainingSessionPlanningDomainService"/>,
/// which changes the session and its trainer's calendar as one (ADR 0117). A caller cannot plan an
/// occurrence and forget the calendar: there is no public way to do the first alone.
/// </para>
/// <para>
/// <b>Whatever it announces has a handler.</b> A cancellation, whichever road reached
/// it, a moved or canceled occurrence, and a remote room changed once somebody holds a seat (ADR 0139), each
/// translated into a fact Scheduling publishes from an outbox of its own and told to the people it
/// concerns (ADR 0132). A domain event nobody handles is a decision that was never finished
/// (ADR 0002), so another arrives with its first handler.
/// </para>
/// </remarks>
public sealed partial class TrainingSession : AggregateRoot<TrainingSessionId>
{
    /// <summary>
    /// How long before an occurrence starts a planned reschedule must be recorded.
    /// </summary>
    /// <remarks>
    /// A business rule: the participants are owed two days to rearrange theirs. It does not apply
    /// to a reschedule that is <see cref="RescheduleReason.Unforeseen"/>, where no notice can be
    /// given by definition.
    /// </remarks>
    public static readonly TimeSpan PlannedRescheduleNotice = TimeSpan.FromHours(48);

    /// <summary>
    /// How long before an occurrence starts a participant may still change their seat for it.
    /// </summary>
    /// <remarks>
    /// A business rule: the trainer is owed two days to know who comes to the room. The last
    /// instant a change is taken is exactly this long before the start (ADR 0142).
    /// </remarks>
    public static readonly TimeSpan SeatChangeNotice = TimeSpan.FromHours(48);

    private readonly List<TrainingOccurrence> _occurrences = [];

    /// <summary>
    /// The training this session delivers, named by Scheduling's own identifier for it.
    /// </summary>
    public TrainingId TrainingId { get; private set; }

    /// <summary>
    /// The trainer responsible for this session: the owner of the training at the moment the
    /// session was created. A session never changes trainer.
    /// </summary>
    public TrainerId TrainerId { get; private set; }

    /// <summary>
    /// Where the session stands. It is born a draft and only moves through <see cref="PublishAsync"/>,
    /// <see cref="Unpublish"/>, <see cref="Cancel"/> and <see cref="Discard"/>.
    /// </summary>
    public TrainingSessionStatus Status { get; private set; } = TrainingSessionStatus.Draft;

    /// <summary>
    /// The occurrences of this session. Read-only: a caller changes them through a behavior method
    /// or not at all.
    /// </summary>
    public IReadOnlyCollection<TrainingOccurrence> Occurrences => _occurrences.AsReadOnly();

    /// <summary>
    /// How the session is delivered, or <see langword="null"/> while a draft has not said.
    /// </summary>
    public DeliveryConfiguration? Delivery { get; private set; }

    /// <summary>
    /// When the session can be enrolled in, or <see langword="null"/> while a draft has not said.
    /// </summary>
    public EnrollmentPeriod? EnrollmentPeriod { get; private set; }

    /// <summary>
    /// The number of participants below which the session is not worth delivering, or
    /// <see langword="null"/> when the trainer set no threshold.
    /// </summary>
    public MinimumParticipants? MinimumParticipants { get; private set; }

    /// <summary>
    /// What a seat costs, or <see langword="null"/> while a draft has not said (ADR 0124).
    /// </summary>
    public Price? Price { get; private set; }

    /// <summary>
    /// The seats currently taken, in the room and in the remote room.
    /// </summary>
    public SeatOccupancy Occupancy { get; private set; } = SeatOccupancy.Empty;

    /// <summary>
    /// The first enrollment freezes the session's terms, including its price. Opening enrollment
    /// leaves this flag false. Once true, it stays true even after the last withdrawal (ADR 0174).
    /// </summary>
    public bool HasEverHadAnEnrollment { get; private set; }

    /// <summary>
    /// Whether the session is kept for the participants it already has and takes no new one,
    /// because its training was withdrawn from its trainer after somebody had enrolled. Once
    /// <see langword="true"/> it stays so (ADR 0118).
    /// </summary>
    public bool KeptForItsParticipants { get; private set; }

    /// <summary>
    /// Whether the session was held to its minimum of participants once its enrollment closed:
    /// canceled below it, confirmed at or above it. Once <see langword="true"/> it stays so — a
    /// session is judged once, and a participant leaving after the close does not reopen the
    /// question (ADR 0121).
    /// </summary>
    public bool EnrollmentSettled { get; private set; }

    /// <summary>
    /// Why and when the session was canceled, or <see langword="null"/> while it is not. A session
    /// canceled before cancellations were recorded has none either.
    /// </summary>
    public SessionCancellation? Cancellation { get; private set; }

    private TrainingSession(TrainingSessionId id, TrainingId trainingId, TrainerId trainerId) : base(id)
    {
        TrainingId = trainingId;
        TrainerId = trainerId;
    }

    /// <summary>
    /// Creates a draft session with the training, the trainer and any suggested price.
    /// The trainer plans occurrences separately.
    /// </summary>
    /// <remarks>
    /// It cannot refuse, because a draft promises nothing: everything a session must have is asked
    /// for at <see cref="PublishAsync"/>, all at once. Whether the training exists and belongs to that
    /// trainer is a fact of another context, settled by the application layer before it calls, and
    /// so is the price the training suggests. The draft starts from that price and owns it from then
    /// on: the trainer changes it with <see cref="ChangePrice"/>, and the training suggesting another
    /// later reprices nothing (ADR 0125).
    /// </remarks>
    /// <param name="id">The identifier of the new session.</param>
    /// <param name="trainingId">The training the session delivers.</param>
    /// <param name="trainerId">The trainer responsible for it.</param>
    /// <param name="suggestedPrice">
    /// The price the training suggests, or <see langword="null"/> when it suggests none.
    /// </param>
    /// <returns>The draft.</returns>
    public static TrainingSession CreateDraft(
        TrainingSessionId id,
        TrainingId trainingId,
        TrainerId trainerId,
        Price? suggestedPrice)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(trainingId);
        ArgumentNullException.ThrowIfNull(trainerId);

        return new TrainingSession(id, trainingId, trainerId) { Price = suggestedPrice };
    }

    /// <summary>
    /// Adds an occurrence to the session, once the trainer's calendar has taken it too.
    /// </summary>
    /// <remarks>
    /// Reached through <see cref="TrainingSessionPlanningDomainService.PlanOccurrence"/>. Every
    /// rule of the session is asked first, so a refusal names the session's rule whenever there is
    /// one; the calendar is asked next, and the session changes only once it has agreed.
    /// </remarks>
    /// <param name="occurrenceId">The identifier of the new occurrence.</param>
    /// <param name="schedule">When it takes place.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="commitTheTrainer">The same change asked of the trainer's calendar.</param>
    /// <returns>
    /// Success, or a refusal: the schedule is frozen, the identifier is taken, the occurrence
    /// would start in the past or overlap another, enrollment would still be open when it
    /// starts, or the calendar refused.
    /// </returns>
    internal Result PlanOccurrence(
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        DateTimeOffset now,
        Func<Result> commitTheTrainer)
    {
        if (_occurrences.Exists(occurrence => occurrence.Id == occurrenceId))
        {
            return Result.Failure(TrainingSessionErrorCodes.DuplicateOccurrence,
                "This session already has an occurrence with that identifier.");
        }

        return EnsureTheScheduleCanBeEdited(now)
            .Bind(() => EnsureFits(schedule, now, moved: null))
            .Bind(commitTheTrainer)
            .Tap(() => _occurrences.Add(TrainingOccurrence.Plan(occurrenceId, schedule)));
    }

    // Keep each factory result at its original position. An invalid time must not hide a
    // calendar conflict on another line, or shift the index the trainer needs to correct it.
    internal Result AddOccurrences(
        IReadOnlyList<Result<OccurrenceSchedule>> schedules,
        DateTimeOffset now,
        Func<TrainingOccurrenceId, OccurrenceSchedule, Result> checkReservation,
        Func<Result> commitTheTrainer)
    {
        if (schedules.Count is < 1 or > OccurrenceRepetition.MaximumCount)
        {
            return Result.Failure(TrainingSessionErrorCodes.InvalidRepetition,
                "Choose between 1 and 1,000 occurrences.");
        }

        var errors = new ErrorCollection();
        var pending = new List<TrainingOccurrence>();
        var candidates = new List<(int Index, OccurrenceSchedule Schedule)>();
        for (var index = 0; index < schedules.Count; index++)
        {
            schedules[index].Switch(
                schedule => candidates.Add((index, schedule)),
                failures => Report(index, failures));
        }

        foreach (var (index, schedule) in candidates)
        {
            var id = TrainingOccurrenceId.Generate();
            var result = EnsureFits(schedule, now, moved: null)
                .Bind(() => candidates.Exists(other => other.Index != index && schedule.Overlaps(other.Schedule))
                    ? OverlappingOccurrences()
                    : Result.Success())
                .Bind(() => checkReservation(id, schedule));
            result.Switch(
                () => pending.Add(TrainingOccurrence.Plan(id, schedule)),
                failures => Report(index, failures));
        }

        errors.AddErrors(EnsureTheScheduleCanBeEdited(now));
        return errors.ToResult()
            .Bind(commitTheTrainer)
            .Tap(() => _occurrences.AddRange(pending));

        void Report(int index, IReadOnlyErrorCollection failures)
            => errors.AddErrors(failures.Select(error =>
                new Error(error.ErrorCode, error.Sentence) { ItemIndex = index }));
    }

    /// <summary>
    /// Changes when an occurrence takes place, by an ordinary edit that leaves no trace, once the
    /// trainer's calendar has moved it too.
    /// </summary>
    /// <remarks>
    /// Allowed only while nobody has enrolled and, once published, until the occurrence begins.
    /// After that the same change is a <see cref="RescheduleOccurrence"/>, with its history, so
    /// that a session that has begun stays begun (LIF-05). A new time chosen after a request ended
    /// without a colleague gives the occurrence back to the session's trainer (SES-35). Reached through
    /// <see cref="TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule"/>.
    /// </remarks>
    /// <param name="occurrenceId">The occurrence to change.</param>
    /// <param name="schedule">Its new schedule.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="commitTheTrainer">The same change asked of the trainer's calendar.</param>
    /// <returns>Success, or the rule that refused the change.</returns>
    internal Result ChangeOccurrenceSchedule(
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule schedule,
        DateTimeOffset now,
        Func<Result> commitTheTrainer)
    {
        var occurrence = _occurrences.Find(candidate => candidate.Id == occurrenceId);
        if (occurrence is null)
        {
            return UnknownOccurrence();
        }

        return EnsureTheScheduleCanBeEdited(now)
            .Bind(() => EnsureItHasNotBegun(occurrence, now))
            .Bind(() => EnsureFits(schedule, now, moved: occurrence))
            .Bind(commitTheTrainer)
            .Tap(() =>
            {
                if (occurrence.NeedsReplacement && schedule != occurrence.Schedule)
                {
                    ExpireLateInvitations(now);
                    occurrence.AssignTo(null);
                }

                occurrence.ChangeSchedule(schedule);
            });
    }

    /// <summary>
    /// Takes an occurrence out of the session.
    /// </summary>
    /// <remarks>
    /// Reached through <see cref="TrainingSessionPlanningDomainService.RemoveOccurrence"/>, which
    /// frees the trainer once the occurrence is gone: nothing refuses giving a slot back today.
    /// </remarks>
    /// <param name="occurrenceId">The occurrence to remove.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: the schedule is frozen, the occurrence is unknown, or the session is
    /// published and the occurrence has begun or is its last one.
    /// </returns>
    internal Result RemoveOccurrence(TrainingOccurrenceId occurrenceId, DateTimeOffset now)
        => EnsureTheScheduleCanBeEdited(now)
            .Bind(() => Remove(occurrenceId, now));

    /// <summary>
    /// Says how the session is delivered, or changes it.
    /// </summary>
    /// <remarks>
    /// Once somebody has enrolled, the mode and the place are frozen and the room's capacity can no
    /// longer fall below occupied and reserved seats. What may still change is what nobody chose
    /// a seat for: the room's capacity going up, or the address of the remote room.
    /// </remarks>
    /// <param name="delivery">The delivery configuration.</param>
    /// <param name="now">The instant used for expired offers and any newly reserved seats.</param>
    /// <param name="changePlace">Checks and updates the calendar before changing the session.</param>
    /// <returns>Success, or every rule that refused the change.</returns>
    internal Result ChangeDelivery(DeliveryConfiguration delivery, DateTimeOffset now, Func<Result> changePlace)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        if (IsFinal)
        {
            return FinalSession();
        }

        if ((HasEverHadAnEnrollment || HostsAGuest || IsHeldByAReplacement(now) || _occurrences.Exists(occurrence => occurrence.ReplacementVenue is not null))
            && (delivery.Mode != Delivery?.Mode || delivery.Location != Delivery?.Location))
        {
            return Result.Failure(TrainingSessionErrorCodes.DeliveryFrozen,
                "Somebody has enrolled: the delivery mode and the place can no longer change.");
        }

        var errors = new ErrorCollection();

        // An occurrence moved elsewhere fills the room it moved to, not this one.
        if (_occurrences.Exists(occurrence => occurrence.ReplacementVenue is null
                && (delivery.OnsiteCapacity?.Seats ?? 0) < occurrence.Occupancy.Onsite + ProtectedPlaces(now)))
        {
            errors.Add(TrainingSessionErrorCodes.CapacityBelowOccupancy,
                "The room's capacity cannot fall below the seats already taken or held in it.");
        }

        if (MinimumParticipants is not null && !delivery.CanSeat(MinimumParticipants.Count))
        {
            errors.Add(TrainingSessionErrorCodes.MinimumAboveCapacity,
                "The session would seat fewer participants than its minimum.");
        }
        else if (_occurrences.Exists(occurrence => occurrence.ReplacementVenue is null && ShrinksBelowTheMinimum(occurrence, delivery)))
        {
            errors.AddErrors(GuestsAboveTheMinimum());
        }

        return errors.ToResult()
            .Bind(changePlace)
            .Tap(() =>
            {
                // Somebody may hold a seat in the remote room: a changed address or instructions is
                // what they must hear of (ADR 0139). Before the first seat, nobody is there to tell.
                var remoteRoomChanged = Status == TrainingSessionStatus.Published
                                        && (HasEverHadAnEnrollment || HostsAGuest)
                                        && delivery.RemoteAccess != Delivery?.RemoteAccess;

                Delivery = delivery;
                AdvanceWaitingList(now);

                if (remoteRoomChanged)
                {
                    AddDomainEvent(new RemoteAccessChangedDomainEvent(Id, TrainingId));
                }
            });
    }

    /// <summary>
    /// Says when the session can be enrolled in, or changes it.
    /// </summary>
    /// <remarks>
    /// A draft takes any period: it is offered to nobody, and publishing it checks the period then.
    /// A published session is offered to everybody, so its period may open in the past — enrollment
    /// is simply open — but may not have closed already: a session nobody can join would only wait
    /// for its enrollment to be settled, and be canceled below its minimum.
    /// </remarks>
    /// <param name="enrollmentPeriod">The enrollment period.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// Success, or a refusal: someone has enrolled or enrollment has been settled, a published session would still
    /// be open for enrollment when its first occurrence starts, or would offer an enrollment that
    /// has already closed, or a waiting member holds a seat before the opening (ADR 0213).
    /// </returns>
    public Result ChangeEnrollmentPeriod(EnrollmentPeriod enrollmentPeriod, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(enrollmentPeriod);

        if (IsFinal)
        {
            return FinalSession();
        }

        if (HasEverHadAnEnrollment || EnrollmentSettled)
        {
            return Result.Failure(TrainingSessionErrorCodes.EnrollmentPeriodFrozen,
                "The enrollment period cannot change after the first enrollment or settlement.");
        }

        if (Status == TrainingSessionStatus.Published
            && ClosesAfter(enrollmentPeriod, _occurrences.Select(occurrence => occurrence.Schedule)))
        {
            return EnrollmentClosesAfterTheFirstOccurrence();
        }

        if (Status == TrainingSessionStatus.Published && enrollmentPeriod.HasClosedAt(now))
        {
            return EnrollmentAlreadyClosed();
        }

        return EnsureNoPrioritySeatIsHeld(now).Tap(() =>
        {
            if (enrollmentPeriod.OpensAt != EnrollmentPeriod?.OpensAt)
            {
                // Another opening has ten days of its own, and first members of its own (WAI-13).
                PriorityServedAt = null;
            }

            EnrollmentPeriod = enrollmentPeriod;
        });
    }

    /// <summary>
    /// Sets the number of participants below which the session is not worth delivering.
    /// </summary>
    /// <param name="minimumParticipants">The threshold.</param>
    /// <returns>
    /// Success, or a refusal: somebody has already enrolled, or a room the session is held in
    /// cannot seat that many.
    /// </returns>
    public Result ChangeMinimumParticipants(MinimumParticipants minimumParticipants)
    {
        ArgumentNullException.ThrowIfNull(minimumParticipants);

        if (IsFinal)
        {
            return FinalSession();
        }

        if (HasEverHadAnEnrollment)
        {
            return Result.Failure(TrainingSessionErrorCodes.MinimumParticipantsFrozen,
                "Somebody has enrolled: the minimum number of participants can no longer change.");
        }

        if (!EveryRoomSeats(minimumParticipants))
        {
            return Result.Failure(TrainingSessionErrorCodes.MinimumAboveCapacity,
                "The minimum number of participants cannot exceed the seats of any room the session is held in.");
        }

        if (!_occurrences.TrueForAll(day => GuestsLeaveTheMinimum(minimumParticipants, DeliveryOf(day), day.Occupancy)))
        {
            return GuestsAboveTheMinimum();
        }

        MinimumParticipants = minimumParticipants;

        return Result.Success();
    }

    // An occurrence held elsewhere may have a smaller room than the usual one (ADR 0195).
    private bool EveryRoomSeats(MinimumParticipants minimum)
        => Delivery is null
           || (Delivery.CanSeat(minimum.Count)
               && _occurrences.TrueForAll(day => Delivery.At(day.ReplacementVenue).CanSeat(minimum.Count)));

    /// <summary>
    /// Sets what a seat in the session costs, or changes it.
    /// </summary>
    /// <remarks>
    /// The price belongs to the session rather than to its training, because it varies with the
    /// season and the place (ADR 0124). Like the enrollment period and the minimum, it is frozen by
    /// the first enrollment: everybody who joins a session pays the same.
    /// </remarks>
    /// <param name="price">The price.</param>
    /// <returns>Success, or a refusal: the session is canceled or completed, or somebody has already enrolled.</returns>
    public Result ChangePrice(Price price)
    {
        ArgumentNullException.ThrowIfNull(price);

        if (IsFinal)
        {
            return FinalSession();
        }

        if (HasEverHadAnEnrollment)
        {
            return Result.Failure(TrainingSessionErrorCodes.PriceFrozen,
                "Somebody has enrolled: the price can no longer change.");
        }

        Price = price;

        return Result.Success();
    }

    /// <summary>
    /// Offers the session for enrollment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is where a draft is asked for everything at once: at least one occurrence, none of
    /// them already started, a delivery configuration, an enrollment period that has not closed yet
    /// and closes no later than the first occurrence starts, a minimum number of participants, a
    /// price, and a training that is on offer. A period that opened in the past is accepted: enrollment is
    /// open from the moment the session is published. Every missing piece is reported together, so the trainer learns about all of them
    /// in one attempt.
    /// </para>
    /// <para>
    /// Whether the training is on offer is held by another context, so the session asks
    /// <paramref name="trainingOffer"/> about its own training rather than being told: publishing
    /// without answering that question does not compile (ADR 0030, ADR 0119).
    /// </para>
    /// </remarks>
    /// <param name="checkCalendar">Verifies travel and availability before publication.</param>
    /// <param name="trainingOffer">Answers whether the session's training is on offer.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the question.</param>
    /// <returns>Success, or every rule the draft does not satisfy yet.</returns>
    internal async Task<Result> PublishAsync(
        ITrainingOffer trainingOffer,
        DateTimeOffset now,
        Func<Result> checkCalendar,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingOffer);

        if (IsFinal)
        {
            return FinalSession();
        }

        if (Status != TrainingSessionStatus.Draft)
        {
            return Result.Failure(TrainingSessionErrorCodes.NotDraft, "This session is already published.");
        }

        var errors = new ErrorCollection();
        var schedules = _occurrences.ConvertAll(occurrence => occurrence.Schedule);

        if (schedules.Count == 0)
        {
            errors.Add(TrainingSessionErrorCodes.NoOccurrence, "A session needs at least one occurrence to be published.");
        }
        else if (schedules.Exists(schedule => schedule.StartsAt <= now))
        {
            errors.Add(TrainingSessionErrorCodes.OccurrenceInThePast,
                "A session cannot be published once one of its occurrences has started.");
        }

        if (Delivery is null)
        {
            errors.Add(TrainingSessionErrorCodes.NoDelivery, "A session needs to say how it is delivered to be published.");
        }

        if (EnrollmentPeriod is null)
        {
            errors.Add(TrainingSessionErrorCodes.NoEnrollmentPeriod,
                "A session needs an enrollment period to be published.");
        }
        else
        {
            if (ClosesAfter(EnrollmentPeriod, schedules))
            {
                errors.Add(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence,
                    "Enrollment closes no later than the first occurrence starts.");
            }

            if (EnrollmentPeriod.HasClosedAt(now))
            {
                errors.Add(TrainingSessionErrorCodes.EnrollmentAlreadyClosed,
                    "Enrollment for this session has already closed: nobody could join it.");
            }
        }

        if (MinimumParticipants is null)
        {
            errors.Add(TrainingSessionErrorCodes.NoMinimumParticipants,
                "A session needs a minimum number of participants to be published.");
        }

        if (Price is null)
        {
            errors.Add(TrainingSessionErrorCodes.NoPrice, "A session needs a price to be published.");
        }

        if (!await trainingOffer.IsOnOfferAsync(TrainingId, cancellationToken).ConfigureAwait(false))
        {
            errors.Add(TrainingSessionErrorCodes.TrainingNotOnOffer,
                "The training this session delivers is not on offer, so the session cannot be published.");
        }

        return errors.ToResult()
            .Bind(checkCalendar)
            .Tap(() => Status = TrainingSessionStatus.Published);
    }

    /// <summary>
    /// Returns a published session to draft before its first enrollment and first occurrence.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The session stops taking enrollments and keeps everything it says: its occurrences, and the
    /// hours they hold in its trainer's calendar, its delivery, its enrollment period and its
    /// minimum. Even a withdrawn enrollment needs its session for the participant's history (ADR 0165).
    /// </para>
    /// <para>
    /// A session that has begun cannot return to a draft, even if nobody joined and the worker
    /// settled it at its start (ADR 0161). A session kept for its participants never returns to
    /// a draft either (ADR 0118).
    /// </para>
    /// <para>
    /// Neither does one whose colleague has yet to answer or has accepted. A request that ended
    /// without a colleague is forgotten: its trainer is to teach the occurrence again (SES-35).
    /// </para>
    /// <para>
    /// Nor does one that holds a seat for a waiting member before its opening, until they answer or the
    /// time ends (ADR 0213).
    /// </para>
    /// </remarks>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or the rule that refused it.</returns>
    public Result Unpublish(DateTimeOffset now)
        => EnsurePublished()
            .Bind(() => !IsHeldByAReplacement(now) ? Result.Success() : HeldByAReplacement())
            .Bind(EnsureItTakesNewParticipants)
            .Bind(EnsureNobodyIsEnrolled)
            .Bind(EnsureNoEnrollmentHistory)
            .Bind(() => EnsureNotOver(now))
            .Bind(() => HasBegun(now)
                ? Result.Failure(TrainingSessionErrorCodes.AlreadyStarted,
                    "A session that has begun cannot return to draft.")
                : Result.Success())
            .Bind(() => EnsureNoPrioritySeatIsHeld(now))
            .Tap(() =>
            {
                EndTheSearchForAColleague(now);
                EndUnansweredOffers(now);
                _waitingEntries.Clear();
                PriorityServedAt = null;
                Status = TrainingSessionStatus.Draft;
            });

    /// <summary>
    /// Moves an occurrence of a published session, and keeps the trace of it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A <see cref="RescheduleReason.Planned"/> move must be recorded at least
    /// <see cref="PlannedRescheduleNotice"/> before the occurrence starts. An
    /// <see cref="RescheduleReason.Unforeseen"/> one owes no notice and may be recorded until the
    /// occurrence was due to end — a trainer taken ill an hour into the morning still has an
    /// occurrence to move. A postponement already confirmed without a date is the exception.
    /// The missed appointment never began and can still be given a new date (ADR 0183).
    /// </para>
    /// <para>
    /// Either way the occurrence actually moves, keeps its duration, starts in the future, overlaps no other
    /// occurrence of the session and stays after the close of enrollment. The session keeps its
    /// trainer and its enrollments: rescheduling an occurrence is not canceling a training.
    /// </para>
    /// <para>
    /// Reached through <see cref="TrainingSessionPlanningDomainService.RescheduleOccurrence"/>. The
    /// trace is written before the calendar is asked, so the calendar is never moved for a
    /// reschedule the session would still refuse.
    /// </para>
    /// </remarks>
    /// <param name="occurrenceId">The occurrence to move.</param>
    /// <param name="newSchedule">When it will take place instead.</param>
    /// <param name="reason">Whether the move is planned or unforeseen.</param>
    /// <param name="rescheduledBy">The account recording the move.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="note">What that person chose to write about it, if anything. Confidential.</param>
    /// <param name="commitTheTrainer">The same move asked of the trainer's calendar.</param>
    /// <returns>Success, or the rule that refused the move.</returns>
    internal Result RescheduleOccurrence(
        TrainingOccurrenceId occurrenceId,
        OccurrenceSchedule newSchedule,
        RescheduleReason reason,
        UserId rescheduledBy,
        DateTimeOffset now,
        RescheduleNote? note,
        Func<Result> commitTheTrainer)
    {
        var occurrence = _occurrences.Find(candidate => candidate.Id == occurrenceId);
        if (occurrence is null)
        {
            return UnknownOccurrence();
        }

        if (occurrence.PostponedAt is null && (occurrence.NeedsReplacement || occurrence.ReplacementTrainerId is not null))
        {
            return Result.Failure(TrainingSessionErrorCodes.InvalidReplacement,
                "An occurrence given to a colleague, or that still needs a trainer, cannot be rescheduled.");
        }

        var previousSchedule = occurrence.Schedule;

        return EnsurePublished()
            // Participants have already been told that the original appointment is off.
            .Bind(() => occurrence.PostponedAt is null ? EnsureTheNoticeIsGiven(previousSchedule, reason, now) : Result.Success())
            .Bind(() => EnsureTheDurationIsKept(previousSchedule, newSchedule))
            .Bind(() => EnsureFits(newSchedule, now, moved: occurrence))
            .Bind(() => OccurrenceReschedule.Create(previousSchedule, newSchedule, reason, rescheduledBy, now, note, occurrence.PostponedAt)
                .Match(
                    reschedule => commitTheTrainer().Tap(() =>
                    {
                        var first = FirstSchedule;
                        if (occurrence.PostponedAt is not null)
                        {
                            EndInvitationsFor(occurrenceId, now);
                            occurrence.AssignTo(null);
                        }

                        occurrence.Reschedule(reschedule);
                        RenewIfFirstScheduleChanged(first);
                        AddDomainEvent(new TrainingOccurrenceRescheduledDomainEvent(
                            Id,
                            TrainingId,
                            occurrenceId,
                            previousSchedule,
                            newSchedule,
                            reason));
                    }),
                    Result.Failure));
    }

    /// <summary>
    /// Calls off a published session that has not taken place.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A trainer can cancel only a published session. The cancellation event lets other
    /// aggregates decide what happens to the enrollments.
    /// </para>
    /// <para>
    /// A session whose every occurrence is over is not canceled either. It was delivered or it was
    /// not, and neither is a cancellation — the same reason an occurrence that is over is never
    /// rescheduled. A session still under way may be canceled: what remains of it will not take
    /// place. Reached through <see cref="TrainingSessionPlanningDomainService.Cancel"/>, which frees
    /// the trainer of every occurrence the session held.
    /// </para>
    /// <para>
    /// The session keeps why: the cancellation is judged at the instant it records, stays on the
    /// session, and is what the notice to its participants names.
    /// </para>
    /// <para>
    /// Every cancellation is announced, whichever road reached it, by
    /// <see cref="TrainingSessionCanceledDomainEvent"/>: the cause travels, the note does not
    /// (ADR 0132).
    /// </para>
    /// </remarks>
    /// <param name="cancellation">Why, when, and by whom when a person decided it.</param>
    /// <returns>
    /// Success, or a refusal when the session is a draft, already canceled or completed, or already over.
    /// </returns>
    internal Result Cancel(SessionCancellation cancellation)
    {
        ArgumentNullException.ThrowIfNull(cancellation);

        return EnsurePublished()
            .Bind(() => EnsureNotOver(cancellation.CanceledAt))
            .Tap(() => RecordCancellation(cancellation));
    }

    private void RecordCancellation(SessionCancellation cancellation)
    {
        Status = TrainingSessionStatus.Canceled;
        AdvanceWaitingList(cancellation.CanceledAt);
        Cancellation = cancellation;
        foreach (var occurrence in FreedColleagues.ClassesTheyWereToTeach(this))
        {
            // The cancellation tells the colleague that they are free, so the question ends without its own notice.
            EndTheReturnOf(occurrence.Id, cancellation.CanceledAt);
        }

        foreach (var proposal in _replacements.Where(item => item.IsUnanswered))
        {
            End(proposal, proposal.AsksForAReturn ? ReplacementOutcome.ReturnWithdrawn : ReplacementOutcome.Expired, cancellation.CanceledAt);
        }

        AddDomainEvent(new TrainingSessionCanceledDomainEvent(
            Id,
            TrainingId,
            TrainerId,
            cancellation.Cause,
            _occurrences.Select(occurrence => occurrence.Schedule).MinBy(schedule => schedule.StartsAt)!));
    }

    /// <summary>
    /// Completes the session once every one of its occurrences has an outcome (ADR 0145).
    /// </summary>
    /// <remarks>
    /// It judges only what is due: a session that is not published, or one of whose occurrences has no outcome
    /// yet, is left as it is, so the same facts can be offered at any time. The outcomes are a fact
    /// the attendance sheets answer, and the session decides what they mean for it.
    /// </remarks>
    /// <param name="occurrencesWithAnOutcome">The occurrences with a recorded outcome.</param>
    /// <returns>Success, whether or not the session became completed.</returns>
    public Result Complete(IReadOnlyCollection<TrainingOccurrenceId> occurrencesWithAnOutcome)
    {
        ArgumentNullException.ThrowIfNull(occurrencesWithAnOutcome);

        if (Status != TrainingSessionStatus.Published
            || !_occurrences.TrueForAll(occurrence => !occurrence.NeedsReplacement && occurrencesWithAnOutcome.Contains(occurrence.Id)))
        {
            return Result.Success();
        }

        Status = TrainingSessionStatus.Completed;
        AddDomainEvent(new TrainingSessionCompletedDomainEvent(Id));

        return Result.Success();
    }

    /// <summary>
    /// Discards the session, which only a draft can be.
    /// </summary>
    /// <remarks>
    /// Only a draft without enrollment history can be discarded. It becomes
    /// <see cref="TrainingSessionStatus.Discarded"/> and the repository removes it, under this
    /// rule. A published session is canceled instead, and a canceled one
    /// is kept, because somebody was told it would take place. Reached through
    /// <see cref="TrainingSessionPlanningDomainService.Discard"/>, which frees the trainer of every
    /// occurrence the draft held.
    /// </remarks>
    /// <returns>Success, or a refusal for a non-draft or a draft with enrollment history.</returns>
    internal Result Discard()
    {
        if (Status != TrainingSessionStatus.Draft)
        {
            return Result.Failure(TrainingSessionErrorCodes.NotDraft,
                "Only a draft is discarded: a published session is canceled, and a canceled one is kept.");
        }

        return EnsureNoEnrollmentHistory()
            .Tap(() => Status = TrainingSessionStatus.Discarded);
    }

    private Result EnsureNoEnrollmentHistory()
        => HasEverHadAnEnrollment
            ? Result.Failure(TrainingSessionErrorCodes.EnrollmentHasBegun,
                "A session that received an enrollment cannot return to draft or be discarded.")
            : Result.Success();

    // Before ADR 0165 a trainer could return a session to draft after the last withdrawal.
    // A final withdrawal must still release the calendar without deleting enrollment history.
    private Result EndDraft(CancellationCause cause, DateTimeOffset now)
    {
        if (!HasEverHadAnEnrollment)
        {
            return Discard();
        }

        if (!IsOver(now))
        {
            RecordCancellation(SessionCancellation.ByTheSystem(cause, now));
        }

        return Result.Success();
    }

    /// <summary>
    /// Answers the withdrawal of its training from its trainer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A session with at least one participant is delivered whatever became of its training,
    /// because somebody paid for it: it is kept, and takes nobody new. A published session with
    /// nobody in it is called off, unless it is already over. A draft without enrollment history is discarded when the
    /// withdrawal is <see cref="TrainingWithdrawal.Final"/>, and left as it is when the training
    /// may come back. A canceled session no longer changes (ADR 0118).
    /// </para>
    /// <para>
    /// It cannot refuse: the training is gone whether the session agrees or not, so the answer is
    /// what the session does about it. Reached through
    /// <see cref="TrainingSessionPlanningDomainService.WithdrawTraining"/>.
    /// </para>
    /// </remarks>
    /// <param name="withdrawal">Whether the trainer may ever deliver the training again.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="freeTheTrainer">
    /// Frees the trainer of the session, once it will not take place, and answers whether the
    /// calendar allowed it.
    /// </param>
    /// <returns>Success, or the calendar's refusal to free the trainer, which nothing raises today.</returns>
    internal Result LoseItsTraining(TrainingWithdrawal withdrawal, DateTimeOffset now, Func<Result> freeTheTrainer)
    {
        if (Status == TrainingSessionStatus.Draft)
        {
            return withdrawal.Equals(TrainingWithdrawal.Final)
                ? EndDraft(CancellationCause.TrainingWithdrawn, now).Bind(freeTheTrainer)
                : Result.Success();
        }

        if (Status != TrainingSessionStatus.Published)
        {
            return Result.Success();
        }

        if (!Occupancy.Equals(SeatOccupancy.Empty))
        {
            KeptForItsParticipants = true;
            AdvanceWaitingList(now);

            return Result.Success();
        }

        return IsOver(now)
            ? Result.Success()
            : Cancel(SessionCancellation.ByTheSystem(CancellationCause.TrainingWithdrawn, now)).Bind(freeTheTrainer);
    }

    /// <summary>
    /// Holds the session to its minimum of participants once its enrollment has closed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A published session whose enrollment closed below its minimum is not worth delivering, so
    /// it is canceled, whoever enrolled — unless the session has already begun
    /// (ADR 0123). Enrollment may close at that very instant. A session that reached its minimum
    /// is confirmed, even if a participant leaves before the worker runs (ADR 0161).
    /// A session kept for its participants is held to the same minimum (ADR 0121).
    /// </para>
    /// <para>
    /// It cannot refuse, and it judges only what is due: a session that is not published, whose
    /// enrollment is still open, or that was already settled is left as it is, so the same instant
    /// can be asked of any session at any time. Reached through
    /// <see cref="TrainingSessionPlanningDomainService.SettleEnrollment"/>.
    /// </para>
    /// </remarks>
    /// <param name="now">The present instant.</param>
    /// <param name="freeTheTrainer">
    /// Frees the trainer of the session, once it will not take place, and answers whether the
    /// calendar allowed it.
    /// </param>
    /// <returns>Success, or the calendar's refusal to free the trainer, which nothing raises today.</returns>
    internal Result SettleEnrollment(DateTimeOffset now, Func<Result> freeTheTrainer)
    {
        if (Status != TrainingSessionStatus.Published
            || EnrollmentSettled
            || EnrollmentPeriod is null
            || EnrollmentPeriod.ClosesAt > now)
        {
            return Result.Success();
        }

        EnrollmentSettled = true;
        AdvanceWaitingList(now);

        return !MeetsMinimum && !HasBegun(now)
            ? Cancel(SessionCancellation.ByTheSystem(CancellationCause.BelowMinimum, now)).Bind(freeTheTrainer)
            : Result.Success();
    }

    /// <summary>
    /// Answers its trainer being taken away from it: deleted with their account, or suspended.
    /// </summary>
    /// <remarks>
    /// Nobody is left to deliver it, so the one exception to a session with participants being
    /// delivered: a published session is called off, whoever enrolled, unless it is already over.
    /// A draft without enrollment history is discarded when the withdrawal is <see cref="TrainerWithdrawal.Final"/>, and
    /// left as it is when the trainer may come back; a canceled session no longer changes, and a
    /// reinstatement brings none back. It cannot refuse, for the reason
    /// <see cref="LoseItsTraining"/> cannot. Reached through
    /// <see cref="TrainingSessionPlanningDomainService.WithdrawTrainer"/> (ADR 0118).
    /// </remarks>
    /// <param name="withdrawal">Whether the trainer may ever deliver again.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="freeTheTrainer">
    /// Frees the trainer of the session, once it will not take place, and answers whether the
    /// calendar allowed it.
    /// </param>
    /// <returns>Success, or the calendar's refusal to free the trainer, which nothing raises today.</returns>
    internal Result LoseItsTrainer(TrainerWithdrawal withdrawal, DateTimeOffset now, Func<Result> freeTheTrainer)
    {
        if (Status == TrainingSessionStatus.Draft)
        {
            return withdrawal.Equals(TrainerWithdrawal.Final)
                ? EndDraft(CancellationCause.TrainerWithdrawn, now).Bind(freeTheTrainer)
                : Result.Success();
        }

        return Status == TrainingSessionStatus.Published && !IsOver(now)
            ? Cancel(SessionCancellation.ByTheSystem(CancellationCause.TrainerWithdrawn, now)).Bind(freeTheTrainer)
            : Result.Success();
    }

    /// <summary>
    /// Takes one seat of a kind for an enrollment being made.
    /// </summary>
    /// <remarks>
    /// The room's capacity is enforced here, inside the aggregate that owns the count, so two
    /// enrollments racing for its last seat meet on this aggregate's version and one of them loses.
    /// A remote seat is never refused for want of room: only the room has a capacity (ADR 0141).
    /// The first seat ever taken is also what freezes the schedule. Reached through
    /// <c>EnrollmentDomainService</c>, which makes the enrollment the seat is taken for in the same
    /// change; a rule holds that nothing else in the product takes one (ADR 0127).
    /// </remarks>
    /// <param name="choice">The kind of seat asked for.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="checkAvailability">
    /// What the enrollment still asks of the member, run once the session itself would give the seat
    /// and before anything changes, or <see langword="null"/> when nothing is left to ask.
    /// </param>
    /// <param name="holder">
    /// The member whose own place in the room this seat replaces (ADR 0211), who waits neither behind their own
    /// request for a seat nor behind those made after it, or <see langword="null"/> for anybody else.
    /// </param>
    /// <returns>
    /// Success, or a refusal: the session is not published, it is kept for the participants it
    /// has, enrollment is not open, the session offers no such seat, the room is full on one of
    /// its occurrences, or the last check refused.
    /// </returns>
    public Result ReserveSeat(
        DeliveryChoice choice, DateTimeOffset now, Func<Result>? checkAvailability = null, UserId? holder = null)
    {
        ArgumentNullException.ThrowIfNull(choice);

        return CheckOpenEnrollment(now)
            .Bind(() => EnsureTheSeatIsOffered(choice))
            .Bind(() => EnsureRoomForEveryOccurrence(choice, now, holder))
            .Bind(checkAvailability ?? Result.Success)
            .Tap(() =>
            {
                TakeSeat(choice);
            });
    }

    /// <summary>
    /// Gives back one seat of a kind, for an enrollment being withdrawn.
    /// </summary>
    /// <remarks>
    /// The seat becomes available again and the schedule stays frozen. Until when an enrollment
    /// may be withdrawn is the enrollment's rule, not the session's. Reached through
    /// <c>EnrollmentDomainService</c>, like <see cref="ReserveSeat"/> (ADR 0127).
    /// </remarks>
    /// <param name="choice">The kind of seat the participant enrolled in.</param>
    /// <param name="occurrencesInTheOtherSeat">
    /// The occurrences for which the participant changed to the other kind of seat, whose count
    /// gives that one back (ADR 0142). Empty for a participant who changed nothing.
    /// </param>
    /// <param name="now">The instant the seat is given back.</param>
    /// <param name="alreadyGivenBack">
    /// The occurrences the participant declined, whose seat was given back then (ADR 0196).
    /// </param>
    /// <returns>
    /// Success, or a refusal: the session is not published, or no seat of that kind is taken.
    /// </returns>
    public Result ReleaseSeat(
        DeliveryChoice choice,
        IReadOnlyCollection<TrainingOccurrenceId> occurrencesInTheOtherSeat,
        DateTimeOffset now,
        IReadOnlyCollection<TrainingOccurrenceId>? alreadyGivenBack = null)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(occurrencesInTheOtherSeat);

        return CheckSeatHeld(choice, SeatOn)
            .Bind(EnsurePublished)
            .Tap(() =>
            {
                // Preserve a reached minimum before the first departure. Only the worker may
                // cancel and free the calendar (ADR 0161).
                if (!EnrollmentSettled && EnrollmentPeriod!.HasClosedAt(now) && MeetsMinimum)
                {
                    EnrollmentSettled = true;
                }

                Occupancy = Occupancy.WithOneFewer(choice);
                GiveSeatsBack(_occurrences, SeatOn);
                AdvanceWaitingList(now);
            });

        DeliveryChoice? SeatOn(TrainingOccurrenceId id)
        {
            if (alreadyGivenBack?.Contains(id) == true)
            {
                return null;
            }

            return occurrencesInTheOtherSeat.Contains(id) ? choice.Other : choice;
        }
    }

    // A declined occurrence answers no seat: it was given back when it was declined (ADR 0196).
    private static void GiveSeatsBack(List<TrainingOccurrence> days, Func<TrainingOccurrenceId, DeliveryChoice?> seatOn)
        => days.ForEach(day =>
        {
            if (seatOn(day.Id) is { } seat)
            {
                day.GiveSeatBack(seat);
            }
        });

    private static bool LacksASeat(TrainingOccurrence day, Func<TrainingOccurrenceId, DeliveryChoice?> seatOn)
        => seatOn(day.Id) is { } seat && day.Occupancy.TakenFor(seat) == 0;

    internal Result CheckSeatHeld(DeliveryChoice choice, Func<TrainingOccurrenceId, DeliveryChoice?> seatOn)
        => Occupancy.TakenFor(choice) == 0 || _occurrences.Exists(day => LacksASeat(day, seatOn))
                ? Result.Failure(TrainingSessionErrorCodes.NoSeatToRelease, "No seat of that kind is taken in this session.")
                : Result.Success();

    /// <summary>
    /// Release only the remaining places. A departure cannot reopen enrollment, offer a
    /// place to the waiting list or change the seat counts of classes that already began.
    /// </summary>
    internal Result ReleaseRemainingSeats(
        DeliveryChoice choice, Func<TrainingOccurrenceId, DeliveryChoice?> seatOn, DateTimeOffset now)
    {
        var remaining = _occurrences.FindAll(day => day.NeedsReplacement || day.FirstStart > now);
        if (Occupancy.TakenFor(choice) == 0 || remaining.Exists(day => LacksASeat(day, seatOn)))
        {
            return Result.Failure(TrainingSessionErrorCodes.NoSeatToRelease,
                "No seat of that kind is taken in this session.");
        }

        Occupancy = Occupancy.WithOneFewer(choice);
        GiveSeatsBack(remaining, seatOn);
        return Result.Success();
    }

    /// <summary>
    /// Gives back the seat one participant held for one occurrence, whose others they still attend.
    /// </summary>
    /// <remarks>
    /// The session keeps its number of participants, as after <see cref="MoveSeat"/>: only the
    /// occurrence's own count moves (ADR 0196).
    /// </remarks>
    /// <param name="occurrenceId">The occurrence.</param>
    /// <param name="choice">The kind of seat held for it.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal: the session is not published, or no such seat is taken.</returns>
    internal Result ReleaseOccurrenceSeat(TrainingOccurrenceId occurrenceId, DeliveryChoice choice, DateTimeOffset now)
    {
        var publishedResult = EnsurePublished();
        var occurrence = _occurrences.Find(day => day.Id == occurrenceId);
        return occurrence is null
            ? publishedResult.Bind(UnknownOccurrence)
            : publishedResult.Bind(() => EnsureASeatIsHeld(occurrence, choice)).Tap(() =>
            {
                occurrence.GiveSeatBack(choice);
                AdvanceWaitingList(now);
            });
    }

    /// <summary>
    /// Moves one participant to the other kind of seat for one occurrence.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The participant keeps their enrollment and the session keeps its number of participants:
    /// only the occurrence's own count moves. A seat in the room is taken only while the room has one
    /// left for that occurrence. A seat in the remote room is always given: leaving the room for the remote
    /// room is never refused for want of a seat (ADR 0142).
    /// </para>
    /// <para>
    /// The change is taken until <see cref="SeatChangeNotice"/> before the occurrence starts, that
    /// instant included. Asking for the seat already held changes nothing and is not refused,
    /// however late. Reached through <c>EnrollmentDomainService</c>, like
    /// <see cref="ReserveSeat"/>, so that no seat moves without the enrollment that holds it.
    /// </para>
    /// </remarks>
    /// <param name="occurrenceId">The occurrence the seat is for.</param>
    /// <param name="from">The kind of seat the participant holds for that occurrence.</param>
    /// <param name="to">The kind of seat asked for.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="checkTravel">Checks the member’s itinerary before moving into the room.</param>
    /// <returns>
    /// Success, or a refusal: the session is not published, it has no such occurrence, it offers
    /// no such seat, nobody holds the seat left, the occurrence has begun, it starts in less than
    /// the notice, or the room is full for that occurrence.
    /// </returns>
    public Result MoveSeat(TrainingOccurrenceId occurrenceId, DeliveryChoice from, DeliveryChoice to, DateTimeOffset now,
        Func<TrainingOccurrence, Result>? checkTravel = null)
    {
        ArgumentNullException.ThrowIfNull(occurrenceId);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        var publishedResult = EnsurePublished();
        var occurrence = _occurrences.Find(candidate => candidate.Id == occurrenceId);

        if (occurrence is null)
        {
            return publishedResult.Bind(UnknownOccurrence);
        }

        return publishedResult
            .Bind(() => EnsureTheSeatIsOffered(to))
            .Bind(() => to == from
                ? Result.Success()
                : EnsureASeatIsHeld(occurrence, from)
                    .Bind(() => EnsureTheSeatMayStillChange(occurrence, to, now))
                    .Bind(() => EnsureTheRoomSeats(occurrence, to, now))
                    .Bind(() => to == DeliveryChoice.Onsite && occurrence.PostponedAt is null && checkTravel is not null
                        ? checkTravel(occurrence)
                        : Result.Success())
                    .Tap(() =>
                    {
                        occurrence.MoveSeat(from, to);
                        AdvanceWaitingList(now);
                    }));
    }

    private static Result EnsureASeatIsHeld(TrainingOccurrence occurrence, DeliveryChoice choice)
        => occurrence.Occupancy.TakenFor(choice) == 0
            ? Result.Failure(TrainingSessionErrorCodes.NoSeatToRelease, "No seat of that kind is taken for that occurrence.")
            : Result.Success();

    private Result Remove(TrainingOccurrenceId occurrenceId, DateTimeOffset now)
    {
        var occurrence = _occurrences.Find(candidate => candidate.Id == occurrenceId);
        if (occurrence is null)
        {
            return UnknownOccurrence();
        }

        return EnsureItHasNotBegun(occurrence, now)
            .Bind(() => Status == TrainingSessionStatus.Published && _occurrences.Count == 1
                ? Result.Failure(TrainingSessionErrorCodes.NoOccurrence,
                    "A published session keeps at least one occurrence.")
                : Result.Success())
            .Tap(() => _occurrences.Remove(occurrence));
    }

    // An ordinary edit leaves no trace, so it would erase the start that HasBegun remembers. A
    // draft was offered to nobody, and its past dates are still corrected.
    private Result EnsureItHasNotBegun(TrainingOccurrence occurrence, DateTimeOffset now)
        => Status == TrainingSessionStatus.Published && occurrence.FirstStart <= now
            ? OccurrenceBegun()
            : Result.Success();

    private static Result OccurrenceBegun() => Result.Failure(TrainingSessionErrorCodes.OccurrenceBegun,
        "This occurrence has begun. It can no longer be removed or canceled, and moves only through a reschedule.");

    /// <summary>
    /// Refuses a session that is canceled or completed, which no longer changes (ADR 0145).
    /// </summary>
    /// <remarks>
    /// Asked by <c>EnrollmentDomainService</c> before anything an enrollment says, so that a
    /// participant of a session that is over hears why it no longer changes, not what became of
    /// their seat with it.
    /// </remarks>
    /// <returns>Success, or the refusal of a canceled or a completed session.</returns>
    internal Result EnsureNotFinal() => IsFinal ? FinalSession() : Result.Success();

    private Result EnsurePublished()
    {
        if (IsFinal)
        {
            return FinalSession();
        }

        if (Status != TrainingSessionStatus.Published)
        {
            return Result.Failure(TrainingSessionErrorCodes.NotPublished, "This session is not published.");
        }

        return Result.Success();
    }

    private Result EnsureNotOver(DateTimeOffset now)
    {
        if (IsOver(now))
        {
            return Result.Failure(TrainingSessionErrorCodes.AlreadyOver,
                "Every occurrence of this session is over: it can no longer be canceled or taken back to a draft.");
        }

        return Result.Success();
    }

    private bool MeetsMinimum => MinimumParticipants is not null && Occupancy.Total >= MinimumParticipants.Count;

    /// <summary>
    /// Whether every occurrence is over. One that needs a trainer or awaits a new date keeps the
    /// session open, whatever its former slot (ADR 0186).
    /// </summary>
    internal bool IsOver(DateTimeOffset now)
        => _occurrences.TrueForAll(occurrence => !occurrence.NeedsReplacement && occurrence.Schedule.EndsAt <= now);

    /// <summary>
    /// The earliest start still scheduled, or <see langword="null"/> while every occurrence awaits
    /// a new date. A former slot is announced to nobody as the day the session begins (ADR 0186).
    /// </summary>
    public DateTimeOffset? FirstScheduledStart => _occurrences
        .Where(occurrence => !occurrence.AwaitsNewDate)
        .Min(occurrence => (DateTimeOffset?)occurrence.Schedule.StartsAt);

    /// <summary>
    /// The latest end still scheduled, or <see langword="null"/> while every occurrence awaits a
    /// new date. A former slot neither keeps an enrollment active nor ends one (ADR 0186).
    /// </summary>
    public DateTimeOffset? LastScheduledEnd => _occurrences
        .Where(occurrence => !occurrence.AwaitsNewDate)
        .Max(occurrence => (DateTimeOffset?)occurrence.Schedule.EndsAt);

    /// <summary>
    /// Whether any occurrence has reached its first start. Moving it later cannot reopen withdrawal
    /// or allow cancellation for falling below the minimum (ADR 0123, ADR 0162).
    /// </summary>
    internal bool HasBegun(DateTimeOffset now)
        => _occurrences.Exists(occurrence => !occurrence.NeedsReplacement && occurrence.FirstStart <= now);

    private Result EnsureItTakesNewParticipants()
    {
        if (KeptForItsParticipants)
        {
            return Result.Failure(TrainingSessionErrorCodes.SessionKeptForParticipants,
                "This session is reserved for its current participants. No new participants can enroll.");
        }

        return Result.Success();
    }

    private Result EnsureNobodyIsEnrolled()
    {
        if (!Occupancy.Equals(SeatOccupancy.Empty) || HostsAGuest)
        {
            return Result.Failure(TrainingSessionErrorCodes.HasParticipants,
                "Somebody is enrolled in this session: it can no longer be taken back to a draft.");
        }

        return Result.Success();
    }

    private Result EnsureTheScheduleCanBeEdited(DateTimeOffset now)
    {
        if (IsHeldByAReplacement(now))
        {
            return HeldByAReplacement();
        }

        if (IsFinal)
        {
            return FinalSession();
        }

        if (HasEverHadAnEnrollment || HostsAGuest)
        {
            return Result.Failure(TrainingSessionErrorCodes.ScheduleFrozen,
                "Somebody has enrolled: an occurrence now changes through a reschedule, and the session ends through a cancellation.");
        }

        return Result.Success();
    }

    /// <summary>
    /// Whether a schedule can take its place among the occurrences of this session.
    /// </summary>
    /// <param name="schedule">The schedule to fit in.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="moved">The occurrence the schedule is for when it already exists, so that it is not compared with itself.</param>
    private Result EnsureFits(OccurrenceSchedule schedule, DateTimeOffset now, TrainingOccurrence? moved)
    {
        if (schedule.StartsAt <= now)
        {
            return Result.Failure(TrainingSessionErrorCodes.OccurrenceInThePast, "An occurrence starts in the future.");
        }

        var day = BrusselsTime.DayOf(schedule.StartsAt);
        if (!BelgianCalendar.IsEligible(day))
        {
            return Result.Failure(TrainingSessionErrorCodes.OccurrenceDayUnavailable,
                "An occurrence cannot start on a Sunday or a Belgian public holiday.");
        }

        // A schedule can also arrive as two instants. Its exclusive end may be midnight,
        // but the last instant it occupies must still belong to the start date in Brussels.
        if (BrusselsTime.DayOf(schedule.EndsAt.AddTicks(-1)) != day)
        {
            return Result.Failure(TrainingSessionErrorCodes.OccurrenceEndsAfterMidnight,
                "An occurrence must end by midnight in Brussels.");
        }

        var others = _occurrences
            .Where(occurrence => occurrence.PostponedAt is null && !ReferenceEquals(occurrence, moved))
            .Select(occurrence => occurrence.Schedule)
            .ToList();

        if (others.Exists(schedule.Overlaps))
        {
            return OverlappingOccurrences();
        }

        if (Status == TrainingSessionStatus.Published && EnrollmentPeriod is not null
            && ClosesAfter(EnrollmentPeriod, others.Append(schedule)))
        {
            return EnrollmentClosesAfterTheFirstOccurrence();
        }

        return Result.Success();
    }

    private static Result OverlappingOccurrences()
        => Result.Failure(TrainingSessionErrorCodes.OccurrencesOverlap,
            "Two occurrences of the same session cannot overlap.");

    private static Result EnsureTheNoticeIsGiven(OccurrenceSchedule current, RescheduleReason reason, DateTimeOffset now)
    {
        if (reason == RescheduleReason.Planned && now > current.StartsAt - PlannedRescheduleNotice)
        {
            return Result.Failure(TrainingSessionErrorCodes.RescheduleNoticeTooShort,
                "A planned reschedule is recorded at least 48 hours before the occurrence starts.");
        }

        if (now >= current.EndsAt)
        {
            return Result.Failure(TrainingSessionErrorCodes.OccurrenceAlreadyOver,
                "An occurrence that is over can no longer be rescheduled.");
        }

        return Result.Success();
    }

    private static Result EnsureTheDurationIsKept(OccurrenceSchedule current, OccurrenceSchedule replacement)
    {
        if (replacement.Duration != current.Duration)
        {
            return Result.Failure(TrainingSessionErrorCodes.RescheduleChangesDuration,
                "A rescheduled occurrence lasts as long as it did.");
        }

        return Result.Success();
    }

    internal Result CheckOpenEnrollment(DateTimeOffset now)
        => EnsurePublished()
            .Bind(EnsureItTakesNewParticipants)
            .Bind(() => EnsureEnrollmentIsOpen(now));

    private Result EnsureEnrollmentIsOpen(DateTimeOffset now)
        => EnsureEnrollmentHasOpened(now)
            .Bind(() => EnrollmentPeriod!.HasClosedAt(now)
                ? Result.Failure(TrainingSessionErrorCodes.EnrollmentClosed, "Enrollment has closed.")
                : Result.Success());

    private Result EnsureTheSeatIsOffered(DeliveryChoice choice)
        => Delivery is null || !Delivery.Offers(choice)
            ? Result.Failure(TrainingSessionErrorCodes.SeatNotOffered, "This session offers no seat of that kind.")
            : Result.Success();

    // An onsite enrollment requires a free seat at every occurrence.
    // Only the room runs out of seats: a remote room takes whoever asks (ADR 0141).
    private Result EnsureRoomForEveryOccurrence(DeliveryChoice choice, DateTimeOffset now, UserId? holder = null)
        => choice == DeliveryChoice.Onsite && !RoomForAnother(now, holder)
            ? Result.Failure(TrainingSessionErrorCodes.SeatsExhausted,
                "The room is full for at least one occurrence.")
            : Result.Success();

    private Result EnsureTheRoomSeats(TrainingOccurrence occurrence, DeliveryChoice choice, DateTimeOffset now)
        => choice == DeliveryChoice.Onsite && !TheRoomHasAPlace(occurrence, now)
            ? Result.Failure(TrainingSessionErrorCodes.SeatsExhausted, "Every seat in the room is taken for that occurrence.")
            : Result.Success();

    private bool TheRoomHasAPlace(TrainingOccurrence occurrence, DateTimeOffset now)
        => occurrence.Occupancy.Onsite + ProtectedPlaces(now) < (DeliveryOf(occurrence)?.OnsiteCapacity?.Seats ?? 0);

    private static Result EnsureTheSeatMayStillChange(TrainingOccurrence occurrence, DeliveryChoice to, DateTimeOffset now)
    {
        if (occurrence.FirstStart <= now)
        {
            return Result.Failure(TrainingSessionErrorCodes.OccurrenceStarted,
                "The seat can no longer change because this occurrence has begun.");
        }

        // Whoever cannot reach the new place may still follow the class remotely, however late the
        // place changed (ADR 0195).
        if (to == DeliveryChoice.Remote && occurrence.ReplacementVenue is not null)
        {
            return Result.Success();
        }

        return now > occurrence.Schedule.StartsAt - SeatChangeNotice
            ? Result.Failure(TrainingSessionErrorCodes.SeatChangeTooLate,
                "You can change your seat up to forty-eight hours before the occurrence starts.")
            : Result.Success();
    }

    private static bool ClosesAfter(EnrollmentPeriod enrollmentPeriod, IEnumerable<OccurrenceSchedule> schedules)
        => schedules.Any(schedule => enrollmentPeriod.ClosesAt > schedule.StartsAt);

    /// <summary>
    /// Whether the session is final, canceled or completed: either way nothing about it
    /// changes anymore (ADR 0145).
    /// </summary>
    private bool IsFinal => Status == TrainingSessionStatus.Canceled || Status == TrainingSessionStatus.Completed;

    private Result FinalSession()
        => Status == TrainingSessionStatus.Canceled
            ? CanceledSession()
            : Result.Failure(TrainingSessionErrorCodes.Completed, "This session is completed and no longer changes.");

    private static Result CanceledSession()
        => Result.Failure(TrainingSessionErrorCodes.Canceled, "This session is canceled and no longer changes.");

    internal static Result UnknownOccurrence()
        => Result.Failure(TrainingSessionErrorCodes.UnknownOccurrence, "This session has no such occurrence.");

    private static Result EnrollmentClosesAfterTheFirstOccurrence()
        => Result.Failure(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence,
            "Enrollment closes no later than the first occurrence starts.");

    private static Result EnrollmentAlreadyClosed()
        => Result.Failure(TrainingSessionErrorCodes.EnrollmentAlreadyClosed,
            "Enrollment for this session has already closed: nobody could join it.");

    /// <summary>The revision participants can reconfirm for this session.</summary>
    public FirstScheduleId FirstScheduleId { get; private set; } = FirstScheduleId.Generate();

    private OccurrenceSchedule? FirstSchedule => _occurrences
        .Where(day => !day.AwaitsNewDate)
        .MinBy(day => day.Schedule.StartsAt)?.Schedule;

    // Only a change to the first dated class invalidates an answer, even when moving
    // a later class ahead of it. Returning to an old slot creates a fresh revision.
    private void RenewIfFirstScheduleChanged(OccurrenceSchedule? previous)
    {
        if (previous != FirstSchedule)
        {
            FirstScheduleId = FirstScheduleId.Generate();
        }
    }
}
