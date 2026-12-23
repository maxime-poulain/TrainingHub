using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

// One missed class caught up on in another session (ADR 0200), once its absence was reported (ADR 0207).
// The place lives in the host session's count for that occurrence, so it moves here, like every other seat,
// from the proposal that holds it on (ADR 0211).
public static partial class EnrollmentDomainService
{
    private const string TooLate = "A make-up class starts within ninety days of the missed class.";

    /// <summary>Asks to make up one class the participant reported they would miss, and was marked absent from.</summary>
    /// <param name="id">The identifier of the new make-up.</param>
    /// <param name="session">The session the class was missed in.</param>
    /// <param name="enrollment">The participant's enrollment in it.</param>
    /// <param name="missed">The sheet of the missed class, or <see langword="null"/> when none was opened.</param>
    /// <param name="earlier">Everything asked for this absence before.</param>
    /// <param name="hostSheets">The sheets of the classes those requests led to.</param>
    /// <param name="wish">The class the participant would like, or <see langword="null"/> to leave the choice to the trainer.</param>
    /// <param name="enrollments">Answers whether the participant is enrolled in the session of that class.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the question.</param>
    /// <returns>
    /// The request, or a refusal: the enrollment ended, the class was not given or holds no absence, nobody
    /// reported that absence before the class, ninety days have passed, the absence is made up, has an open
    /// request or used its three proposals, or the class wished for cannot host.
    /// </returns>
    /// <exception cref="ArgumentException">The enrollment is for another session: a defect of the caller.</exception>
    public static async Task<Result<MakeUp>> RequestMakeUpAsync(
        MakeUpId id,
        TrainingSession session,
        Enrollment enrollment,
        AttendanceSheet? missed,
        IReadOnlyCollection<MakeUp> earlier,
        IReadOnlyCollection<AttendanceSheet> hostSheets,
        (TrainingSession Session, TrainingOccurrenceId OccurrenceId)? wish,
        IEnrollmentRepository enrollments,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(enrollment);
        ArgumentNullException.ThrowIfNull(earlier);
        ArgumentNullException.ThrowIfNull(hostSheets);

        if (enrollment.TrainingSessionId != session.Id)
        {
            throw new ArgumentException("The enrollment is for another session.", nameof(enrollment));
        }

        var absenceResult = EnsureItIsAnAbsence(enrollment, missed)
            .Bind(() => EnsureItWasReported(enrollment, missed!))
            .Bind(() => now < missed!.Schedule.StartsAt + MakeUp.Window ? Result.Success() : Result.Failure(MakeUpErrorCodes.TooLate, TooLate))
            .Bind(() => EnsureItIsNotMadeUp(earlier, hostSheets))
            .Bind(() => earlier.All(makeUp => HasRunItsCourse(makeUp, hostSheets, now))
                ? Result.Success()
                : Result.Failure(MakeUpErrorCodes.AlreadyOpen, "A make-up is already requested or booked for this class."))
            .Bind(() => MakeUp.EnsureAProposalIsLeft(SpentIn(earlier)));
        HostClass? host = null;
        if (wish is { } named)
        {
            absenceResult = await absenceResult.MatchAsync(
                async () => (await FindHostAsync(named.Session, named.OccurrenceId, enrollment, session.TrainingId,
                        missed!.Schedule.StartsAt + MakeUp.Window, enrollments, now, cancellationToken))
                    .Bind(occurrence => Named(named.Session, occurrence))
                    .Match(
                        wished =>
                        {
                            host = wished;
                            return Result.Success();
                        },
                        Result.Failure),
                Result.FailureAsync);
        }

        // A class given without them ends that booking, and this request replaces it.
        var spent = SpentIn(earlier);

        return absenceResult
            .Bind(() => earlier.Where(makeUp => IsOpen(makeUp.Status)).Aggregate(
                Result.Success(), (endedResult, makeUp) => endedResult.Bind(() => makeUp.FindMissed(now))))
            .Match(
                () => MakeUp.Request(id, enrollment.Id, session.TrainingId, missed!, host, spent, now),
                Result<MakeUp>.Failure);
    }

    /// <summary>
    /// Records that the host trainer finds one class of their session equivalent, and holds its place for
    /// the participant until they answer: in the room while it has one, and otherwise remotely (ADR 0211).
    /// </summary>
    /// <param name="host">The session that would host the participant.</param>
    /// <param name="occurrenceId">The class designated.</param>
    /// <param name="makeUp">The request.</param>
    /// <param name="enrollment">The participant's enrollment, marked absent.</param>
    /// <param name="trainer">The trainer who answers.</param>
    /// <param name="enrollments">Answers whether the participant is enrolled in the host session, or has a place in that class already.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the question.</param>
    /// <returns>
    /// Success, or a refusal: the trainer is not responsible for the host session, enrollment has not opened
    /// there, the request was answered or used its three proposals, the class cannot host the participant or already
    /// has a make-up place for them, no place is free on that date, or the guests would leave fewer places than the minimum.
    /// </returns>
    public static async Task<Result> ProposeMakeUpAsync(
        TrainingSession host,
        TrainingOccurrenceId occurrenceId,
        MakeUp makeUp,
        Enrollment enrollment,
        TrainerId trainer,
        IEnrollmentRepository enrollments,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(makeUp);
        EnsureItIsTheAbsentOne(makeUp, enrollment);

        if (trainer != host.TrainerId)
        {
            return Result.Failure(EnrollmentErrorCodes.NotAuthorized, "You cannot make this decision for this enrollment.");
        }

        var hostResult = await FindHostAsync(
            host, occurrenceId, enrollment, makeUp.TrainingId, makeUp.ClosesAt, enrollments, now, cancellationToken);

        // One person sits in a class once, so a second place there could never be confirmed (ENR-100).
        var isThereAlready = await enrollments.HoldsAMakeUpPlaceAsync(occurrenceId, enrollment.Participant, now, cancellationToken);

        return hostResult.Match(
            occurrence => EnsureItMayStillBeMadeUp(enrollment)
                .Bind(() => host.EnsureEnrollmentHasOpened(now))
                .Bind(() => makeUp.EnsureItAwaitsTheTrainer(now))
                .Bind(() => isThereAlready
                    ? Result.Failure(MakeUpErrorCodes.PlaceAlreadyHeld, "The participant already has a make-up place in this class. Choose another one.")
                    : Result.Success())
                .Bind(() => Named(host, occurrence).Match(
                    designated =>
                    {
                        var seat = host.SeatForAGuest(occurrence, now);

                        return host.SeatAGuest(occurrence, seat, now).Bind(() => makeUp.Propose(designated, seat, now));
                    },
                    Result.Failure)),
            Result.Failure);
    }

    /// <summary>
    /// Gives back the place of a proposal nobody answered in time, and counts it among the three unless the
    /// trainer moved the class or left it without a date or a trainer.
    /// </summary>
    /// <remarks>
    /// The settlement does this within a minute of the deadline. Whatever reaches the proposal first does the
    /// same, so the place is given back once and the request reads the same whoever came first.
    /// </remarks>
    /// <param name="host">The session that holds the place, whatever became of it.</param>
    /// <param name="makeUp">The make-up.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when no proposal has lapsed.</returns>
    /// <exception cref="ArgumentException">The session is not the one that holds the place: a defect of the caller.</exception>
    public static Result LapseMakeUp(TrainingSession? host, MakeUp makeUp, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);

        return makeUp.HasLapsed(now)
            ? ReleaseTheHold(host, makeUp, now).Bind(() => makeUp.Lapse(host, now))
            : Result.Success();
    }

    /// <summary>Records that the trainer offers no equivalent class.</summary>
    /// <param name="host">The session that holds a place nobody confirmed in time, if any.</param>
    /// <param name="makeUp">The request.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the request no longer awaits the trainer.</returns>
    public static Result RefuseMakeUp(TrainingSession? host, MakeUp makeUp, DateTimeOffset now)
        => LapseMakeUp(host, makeUp, now).Bind(() => makeUp.Refuse(now));

    /// <summary>
    /// Keeps the place held for the class the trainer designated, once everything is checked again: the date
    /// and the participant's other commitments. Another kind of seat is taken in place of the one held.
    /// </summary>
    /// <param name="host">The session that hosts the participant.</param>
    /// <param name="makeUp">The proposal.</param>
    /// <param name="enrollment">The participant's enrollment, marked absent.</param>
    /// <param name="earlier">Everything asked for this absence.</param>
    /// <param name="hostSheets">The sheets of the classes those requests led to.</param>
    /// <param name="expectedStart">The start the participant was shown.</param>
    /// <param name="seat">The seat they choose for that class.</param>
    /// <param name="appointments">Their other commitments, in every session.</param>
    /// <param name="travelAcknowledgment">The short trip they accept, if any.</param>
    /// <param name="enrollments">Answers whether they enrolled in the host session since.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the question.</param>
    /// <returns>
    /// Success, or a refusal: nothing is proposed, the time to confirm has passed, the class moved or can no
    /// longer host, another commitment overlaps it, or no seat of that kind is free on that date.
    /// </returns>
    public static async Task<Result> ConfirmMakeUpAsync(
        TrainingSession host,
        MakeUp makeUp,
        Enrollment enrollment,
        IReadOnlyCollection<MakeUp> earlier,
        IReadOnlyCollection<AttendanceSheet> hostSheets,
        DateTimeOffset expectedStart,
        DeliveryChoice seat,
        IReadOnlyList<MemberAppointment> appointments,
        TravelAcknowledgment? travelAcknowledgment,
        IEnrollmentRepository enrollments,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(makeUp);
        ArgumentNullException.ThrowIfNull(seat);
        EnsureItIsTheAbsentOne(makeUp, enrollment);

        if (makeUp.Status != MakeUpStatus.Proposed || makeUp.Host is not { } designated)
        {
            return MakeUp.AlreadyAnswered();
        }

        var hostResult = await FindHostAsync(
            host, designated.TrainingOccurrenceId, enrollment, makeUp.TrainingId, makeUp.ClosesAt, enrollments, now, cancellationToken);

        return hostResult.Match(
            occurrence => EnsureItMayStillBeMadeUp(enrollment)
                .Bind(() => EnsureItIsNotMadeUp(earlier, hostSheets))
                .Bind(() => makeUp.EnsureItMayBeConfirmed(occurrence, expectedStart, now))
                .Bind(() => MemberCommitments.CheckAttendance([(occurrence.Schedule, PlaceOf(host, occurrence, seat))],
                    appointments, travelAcknowledgment, sessionVersion: host.RowVersion))
                .Bind(() => makeUp.Seat is { } held
                    ? host.MoveAGuest(occurrence, held, seat, now)
                    : host.SeatAGuest(occurrence, seat, now))
                .Bind(() => makeUp.Book(seat, now)),
            Result.Failure);
    }

    /// <summary>
    /// Gives a request, a proposal or a place up, until the class starts. A place given up goes to the
    /// waiting list first, and uses one of the three proposals unless the trainer moved the class meanwhile or it
    /// has no date or no trainer.
    /// </summary>
    /// <param name="host">The session that keeps a place for the participant, for a proposal or a booking.</param>
    /// <param name="makeUp">The make-up.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when it was already canceled, or a refusal once it ended or the class started.</returns>
    public static Result CancelMakeUp(TrainingSession? host, MakeUp makeUp, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);

        if (makeUp.Status == MakeUpStatus.Canceled)
        {
            return Result.Success();
        }

        return LapseMakeUp(host, makeUp, now).Bind(() =>
        {
            if (!IsOpen(makeUp.Status))
            {
                return MakeUp.AlreadyAnswered();
            }

            return makeUp.Status != MakeUpStatus.Booked || HoldsAPlaceToGiveBack(host, makeUp, now)
                ? ReleaseTheHold(host, makeUp, now).Bind(() => makeUp.Cancel(host, now))
                : Result.Failure(MakeUpErrorCodes.ClassStarted, "This class has started. Its trainer records whether you attended.");
        });
    }

    /// <summary>
    /// Ends whatever is still open for an absence that no longer needs a make-up, or for an enrollment that
    /// ended. A class that has started stays as it was attended.
    /// </summary>
    /// <param name="host">The session that keeps a place for the participant, for a proposal or a booking.</param>
    /// <param name="makeUp">The make-up.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when nothing was left to close.</returns>
    public static Result CloseMakeUp(TrainingSession? host, MakeUp makeUp, DateTimeOffset now)
    {
        return LapseMakeUp(host, makeUp, now).Bind(() =>
            IsOpen(makeUp.Status) && (makeUp.Status != MakeUpStatus.Booked || HoldsAPlaceToGiveBack(host, makeUp, now))
                ? ReleaseTheHold(host, makeUp, now).Bind(() => makeUp.Close(now))
                : Result.Success());
    }

    /// <summary>
    /// Asks the participant again once the class designated has moved. The place stays held while they answer,
    /// for three fresh days. When the new date falls outside the ninety days, the place is given back and the
    /// request goes back to the trainer. So does a proposal from before places were held, which has none to keep.
    /// </summary>
    /// <param name="host">The session that moved the class.</param>
    /// <param name="makeUp">The proposal or the booking.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when the class had begun before it moved and the participant stays on its sheet.</returns>
    public static Result MoveMakeUp(TrainingSession host, MakeUp makeUp, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(makeUp);

        return LapseMakeUp(host, makeUp, now).Bind(() =>
        {
            if (host.Occurrences.SingleOrDefault(day => day.Id == makeUp.Host?.TrainingOccurrenceId) is not { } occurrence
                || (makeUp.Status != MakeUpStatus.Proposed && makeUp.Status != MakeUpStatus.Booked)
                || !HoldsAPlaceToGiveBack(host, makeUp, now))
            {
                return Result.Success();
            }

            return makeUp.Seat is null || occurrence.Schedule.StartsAt > makeUp.ClosesAt
                ? ReleaseTheHold(host, makeUp, now).Bind(() => makeUp.Reopen(now))
                : makeUp.Move(occurrence.Schedule.StartsAt, now);
        });
    }

    /// <summary>
    /// Opens the request again when the class designated will not make up for the absence: its session or
    /// the class was canceled, or its trainer declared it not given. The place went with that class.
    /// </summary>
    /// <param name="host">The session that gave the class.</param>
    /// <param name="makeUp">The proposal or the booking.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when nothing was designated any more.</returns>
    public static Result ReopenMakeUp(TrainingSession host, MakeUp makeUp, DateTimeOffset now)
        => LapseMakeUp(host, makeUp, now).Bind(() => makeUp.Status == MakeUpStatus.Proposed || makeUp.Status == MakeUpStatus.Booked
            ? makeUp.Reopen(now)
            : Result.Success());

    // Whoever enrolls comes to every class, the one held for them included. The hold is given back in the save
    // that seats them, and only if it does (ENR-103). What a waiting member is owed goes before them, as for anybody.
    private static Result TakeTheSeatOfTheirProposals(
        TrainingSession session, IReadOnlyCollection<MakeUp> proposals, DateTimeOffset now, Func<Result> takeTheSeat)
    {
        if (proposals.Any(makeUp => makeUp.Status != MakeUpStatus.Proposed || makeUp.Host!.TrainingSessionId != session.Id))
        {
            throw new ArgumentException("Only what is proposed in this session gives way to the seat.", nameof(proposals));
        }

        var held = proposals.Where(makeUp => makeUp.Seat is not null)
            .Join(session.Occurrences, makeUp => makeUp.Host!.TrainingOccurrenceId, day => day.Id, (makeUp, day) => (day, makeUp.Seat!))
            .ToList();

        return proposals.Aggregate(
            TrainingSession.SeatInPlaceOfTheirHolds(held, takeTheSeat),
            (result, makeUp) => result.Bind(() => makeUp.HasLapsed(now)
                ? makeUp.Lapse(session, now)
                : makeUp.GiveWayToTheirEnrollment(now)));
    }

    private static async Task<Result<TrainingOccurrence>> FindHostAsync(
        TrainingSession host,
        TrainingOccurrenceId occurrenceId,
        Enrollment enrollment,
        TrainingId trainingId,
        DateTimeOffset closesAt,
        IEnrollmentRepository enrollments,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(enrollments);

        if (host.TrainingId != trainingId || host.Id == enrollment.TrainingSessionId
            || await enrollments.HoldsASeatAsync(host.Id, enrollment.Participant, cancellationToken))
        {
            return Result<TrainingOccurrence>.Failure(MakeUpErrorCodes.InvalidHost,
                "Choose a class of the same training, in a session the participant is not enrolled in.");
        }

        return host.FindForAGuest(occurrenceId, now).Bind(occurrence => occurrence.Schedule.StartsAt <= closesAt
            ? Result<TrainingOccurrence>.Success(occurrence)
            : Result<TrainingOccurrence>.Failure(MakeUpErrorCodes.TooLate, TooLate));
    }

    private static Result<HostClass> Named(TrainingSession host, TrainingOccurrence occurrence)
        => HostClass.Create(host.Id, occurrence.Id, occurrence.Schedule.StartsAt);

    // Only a recorded absence counts. A class declined, canceled, not given or missed on break has none.
    private static Result EnsureItIsAnAbsence(Enrollment enrollment, AttendanceSheet? missed)
        => EnsureItMayStillBeMadeUp(enrollment).Bind(() =>
            missed is { Outcome.SaysTheOccurrenceWasGiven: true } && missed.TrainingSessionId == enrollment.TrainingSessionId
            && missed.Entries.Any(entry => entry.EnrollmentId == enrollment.Id && !entry.IsGuest && entry.Mark == AttendanceMark.Absent)
                ? Result.Success()
                : Result.Failure(MakeUpErrorCodes.NotAnAbsence,
                    "Only a class that was given, and where you are marked absent, can be made up."));

    // A report is only taken before the class begins (ATT-29), so one that stands was made in time.
    private static Result EnsureItWasReported(Enrollment enrollment, AttendanceSheet missed)
        => enrollment.HasReportedAbsenceFrom(missed.TrainingOccurrenceId)
            ? Result.Success()
            : Result.Failure(MakeUpErrorCodes.AbsenceNotReported,
                "Only an absence you reported before the class began can be made up.");

    private static Result EnsureItMayStillBeMadeUp(Enrollment enrollment)
        => enrollment.Status == EnrollmentStatus.Confirmed ? Result.Success() : Enrollment.NotActive();

    private static Result EnsureItIsNotMadeUp(IReadOnlyCollection<MakeUp> earlier, IReadOnlyCollection<AttendanceSheet> hostSheets)
        => earlier.Any(makeUp => SheetOf(makeUp, hostSheets) is { } sheet
                && sheet.Entries.Any(entry => entry.EnrollmentId == makeUp.EnrollmentId && entry.MakesUp(sheet.Outcome)))
            ? Result.Failure(MakeUpErrorCodes.AlreadyMadeUp, "You already attended a make-up for this class.")
            : Result.Success();

    // A booking ends once its class was given without the participant. Until the trainer says so, it stands.
    private static bool HasRunItsCourse(MakeUp makeUp, IReadOnlyCollection<AttendanceSheet> hostSheets, DateTimeOffset now)
        => !IsOpen(makeUp.Status.At(makeUp.ConfirmBy, makeUp.ClosesAt, now))
           || (makeUp.Status == MakeUpStatus.Booked && SheetOf(makeUp, hostSheets)?.Outcome is not null);

    private static AttendanceSheet? SheetOf(MakeUp makeUp, IReadOnlyCollection<AttendanceSheet> hostSheets)
        => hostSheets.FirstOrDefault(sheet => sheet.TrainingOccurrenceId == makeUp.Host?.TrainingOccurrenceId);

    private static bool IsOpen(MakeUpStatus status)
        => status == MakeUpStatus.Requested || status == MakeUpStatus.Proposed || status == MakeUpStatus.Booked;

    // A class that awaits a new date never began. One interrupted while under way did, whatever its date now.
    private static bool HoldsAPlaceToGiveBack(TrainingSession? host, MakeUp makeUp, DateTimeOffset now)
        => host?.Status == TrainingSessionStatus.Published
           && host.Occurrences.SingleOrDefault(day => day.Id == makeUp.Host!.TrainingOccurrenceId) is { } occurrence
           && occurrence.InterruptedStart is null && (occurrence.AwaitsNewDate || occurrence.Schedule.StartsAt > now);

    // A class canceled took its places with it, and so did a session that is over or canceled.
    private static Result ReleaseTheHold(TrainingSession? host, MakeUp makeUp, DateTimeOffset now)
    {
        if (makeUp.Seat is not { } seat)
        {
            return Result.Success();
        }

        var occurrenceId = makeUp.Host!.TrainingOccurrenceId;
        if (host?.Id != makeUp.Host.TrainingSessionId)
        {
            throw new ArgumentException("The session is not the one that holds the place.", nameof(host));
        }

        return host.Status == TrainingSessionStatus.Published && host.Occurrences.Any(day => day.Id == occurrenceId)
            ? host.ReleaseAGuest(occurrenceId, seat, now)
            : Result.Success();
    }

    // Each request starts from what the earlier ones used. A booking still open here is about to be found missed.
    private static SpentProposals SpentIn(IReadOnlyCollection<MakeUp> earlier)
        => earlier.Select(makeUp => makeUp.Status == MakeUpStatus.Booked ? makeUp.SpentOnceMissed : makeUp.SpentProposals)
               .MaxBy(spent => spent.Count)
           ?? SpentProposals.None;

    private static void EnsureItIsTheAbsentOne(MakeUp makeUp, Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.Id != makeUp.EnrollmentId)
        {
            throw new ArgumentException("The make-up is for another enrollment.", nameof(enrollment));
        }
    }
}
