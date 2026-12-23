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
// The place lives in the host session's count for that occurrence, so it moves here, like every other seat.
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
    /// reported that absence before the class, ninety days have passed, the absence is made up or has an open
    /// request, or the class wished for cannot host.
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
                : Result.Failure(MakeUpErrorCodes.AlreadyOpen, "A make-up is already requested or booked for this class."));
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
        return absenceResult
            .Bind(() => earlier.Where(makeUp => IsOpen(makeUp.Status)).Aggregate(
                Result.Success(), (endedResult, makeUp) => endedResult.Bind(() => makeUp.FindMissed(now))))
            .Match(
                () => MakeUp.Request(id, enrollment.Id, session.TrainingId, missed!, host, now),
                Result<MakeUp>.Failure);
    }

    /// <summary>
    /// Records that the host trainer finds one class of their session equivalent. No place is held until
    /// the participant confirms.
    /// </summary>
    /// <param name="host">The session that would host the participant.</param>
    /// <param name="occurrenceId">The class designated.</param>
    /// <param name="makeUp">The request.</param>
    /// <param name="enrollment">The participant's enrollment, marked absent.</param>
    /// <param name="trainer">The trainer who answers.</param>
    /// <param name="enrollments">Answers whether the participant is enrolled in the host session.</param>
    /// <param name="now">The present instant.</param>
    /// <param name="cancellationToken">A token to cancel the question.</param>
    /// <returns>
    /// Success, or a refusal: the trainer is not responsible for the host session, the request was answered,
    /// the class cannot host the participant, or no place is free on that date.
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

        return hostResult.Match(
            occurrence => EnsureItMayStillBeMadeUp(enrollment)
                .Bind(() => host.EnsureAGuestFindsAPlace(occurrence, now))
                .Bind(() => Named(host, occurrence).Match(designated => makeUp.Propose(designated, now), Result.Failure)),
            Result.Failure);
    }

    /// <summary>Records that the trainer offers no equivalent class.</summary>
    /// <param name="makeUp">The request.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when the request no longer awaits the trainer.</returns>
    public static Result RefuseMakeUp(MakeUp makeUp, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);

        return makeUp.Refuse(now);
    }

    /// <summary>
    /// Takes a place for the class the trainer designated, once everything is checked again: the date, the
    /// participant's other commitments, and the seats left after every reservation of the waiting list.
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
                .Bind(() => host.SeatAGuest(occurrence, seat, now))
                .Bind(() => makeUp.Book(seat, now)),
            Result.Failure);
    }

    /// <summary>
    /// Gives a request, a proposal or a place up, until the class starts. A place given up goes to the
    /// waiting list first.
    /// </summary>
    /// <param name="host">The session that hosts the participant, for a booking.</param>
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

        if (!IsOpen(makeUp.Status))
        {
            return MakeUp.AlreadyAnswered();
        }

        if (makeUp.Status != MakeUpStatus.Booked)
        {
            return makeUp.Cancel(now);
        }

        return HoldsAPlaceToGiveBack(host, makeUp, now)
            ? GiveThePlaceBack(host!, makeUp, now).Bind(() => makeUp.Cancel(now))
            : Result.Failure(MakeUpErrorCodes.ClassStarted, "This class has started. Its trainer records whether you attended.");
    }

    /// <summary>
    /// Ends whatever is still open for an absence that no longer needs a make-up, or for an enrollment that
    /// ended. A class that has started stays as it was attended.
    /// </summary>
    /// <param name="host">The session that hosts the participant, for a booking.</param>
    /// <param name="makeUp">The make-up.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when nothing was left to close.</returns>
    public static Result CloseMakeUp(TrainingSession? host, MakeUp makeUp, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);

        if (makeUp.Status != MakeUpStatus.Booked)
        {
            return IsOpen(makeUp.Status) ? makeUp.Close(now) : Result.Success();
        }

        return HoldsAPlaceToGiveBack(host, makeUp, now)
            ? GiveThePlaceBack(host!, makeUp, now).Bind(() => makeUp.Close(now))
            : Result.Success();
    }

    /// <summary>
    /// Asks the participant again once the class designated has moved. The place is given back meanwhile,
    /// and the request goes back to the trainer when the new date falls outside the ninety days.
    /// </summary>
    /// <param name="host">The session that moved the class.</param>
    /// <param name="makeUp">The proposal or the booking.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when the class had begun before it moved and the participant stays on its sheet.</returns>
    public static Result MoveMakeUp(TrainingSession host, MakeUp makeUp, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(makeUp);

        if (host.Occurrences.SingleOrDefault(day => day.Id == makeUp.Host?.TrainingOccurrenceId) is not { } occurrence
            || (makeUp.Status == MakeUpStatus.Proposed && now >= makeUp.ConfirmBy))
        {
            return Result.Success();
        }

        if (makeUp.Status == MakeUpStatus.Proposed)
        {
            return makeUp.Move(occurrence.Schedule.StartsAt, now);
        }

        return makeUp.Status == MakeUpStatus.Booked && HoldsAPlaceToGiveBack(host, makeUp, now)
            ? GiveThePlaceBack(host, makeUp, now).Bind(() => makeUp.Move(occurrence.Schedule.StartsAt, now))
            : Result.Success();
    }

    /// <summary>
    /// Opens the request again when the class designated will not make up for the absence: its session or
    /// the class was canceled, or its trainer declared it not given.
    /// </summary>
    /// <param name="makeUp">The proposal or the booking.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, also when nothing was designated any more.</returns>
    public static Result ReopenMakeUp(MakeUp makeUp, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(makeUp);

        return makeUp.Status == MakeUpStatus.Proposed || makeUp.Status == MakeUpStatus.Booked ? makeUp.Reopen(now) : Result.Success();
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

    private static Result GiveThePlaceBack(TrainingSession host, MakeUp makeUp, DateTimeOffset now)
        => host.ReleaseOccurrenceSeat(makeUp.Host!.TrainingOccurrenceId, makeUp.Seat!, now);

    private static void EnsureItIsTheAbsentOne(MakeUp makeUp, Enrollment enrollment)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        if (enrollment.Id != makeUp.EnrollmentId)
        {
            throw new ArgumentException("The make-up is for another enrollment.", nameof(enrollment));
        }
    }
}
