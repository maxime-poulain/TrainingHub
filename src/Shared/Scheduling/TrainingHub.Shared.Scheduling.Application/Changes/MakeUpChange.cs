using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Changes;

/// <summary>
/// The steps of a make-up class, once for both stacks (ADR 0200).
/// </summary>
/// <remarks>
/// <para>
/// A make-up of somebody else, and a session that is not the caller's, answer the not found of one that
/// does not exist (ADR 0122).
/// </para>
/// <para>
/// A place is held in the host session's row from the proposal on (ADR 0211), so two requests for the last
/// one meet on its version: a proposal, an enrollment, a seat change or an offer, whichever saves first wins. A request writes the
/// enrollment and the missed class's sheet with it, although neither changes: an exclusion or a corrected
/// mark at the same moment then wins or loses as a whole.
/// </para>
/// </remarks>
public sealed class MakeUpChange(
    IMakeUpRepository makeUps,
    IEnrollmentRepository enrollments,
    ITrainingSessionRepository sessions,
    IAttendanceSheetRepository sheets,
    ICurrentUserService caller,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <summary>Asks to make up a class the caller was marked absent from.</summary>
    /// <param name="makeUpId">The identifier of the new make-up.</param>
    /// <param name="request">The missed class, and the class wished for.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the request was refused.</returns>
    public async Task<Result> RequestAsync(MakeUpId makeUpId, MakeUpRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var enrollment = await EnrollmentChange.FindOwnAsync(
            enrollments, UserId.Create(caller.UserId), request.EnrollmentId, cancellationToken);
        var session = enrollment is null ? null : await sessions.GetEnrolledInAsync(enrollment.TrainingSessionId, cancellationToken);
        var missedId = TrainingOccurrenceId.Create(request.TrainingOccurrenceId);
        if (enrollment is null || session is null || session.Occurrences.All(day => day.Id != missedId))
        {
            return Missing();
        }

        (TrainingSession, TrainingOccurrenceId)? wish = null;
        if (request.WishedClass is { } wished)
        {
            if (await sessions.GetPublishedAsync(TrainingSessionId.Create(wished.TrainingSessionId), cancellationToken) is not { } host)
            {
                return Missing();
            }

            wish = (host, TrainingOccurrenceId.Create(wished.TrainingOccurrenceId));
        }

        var now = clock.GetUtcNow();
        var missed = await sheets.GetByOccurrenceAsync(missedId, cancellationToken);
        var earlier = await makeUps.GetByAbsenceAsync(enrollment.Id, missedId, cancellationToken);

        // A proposal nobody answered is read as the settlement will leave it: still open, or closed by the third one. Either
        // refuses this request, so nothing of it is saved here.
        foreach (var previous in earlier.Where(item => item.Status.HasLapsed(item.ConfirmBy, now)))
        {
            EnrollmentDomainService.LapseMakeUp(await FindHolderAsync(previous, sessions, cancellationToken), previous, now)
                .Switch(() => { }, errors => throw Refused(errors));
        }

        var requestResult = await EnrollmentDomainService.RequestMakeUpAsync(makeUpId, session, enrollment, missed, earlier,
            await SheetsOfAsync(earlier, cancellationToken), wish, enrollments, now, cancellationToken);

        return await requestResult.MatchAsync(
            async makeUp =>
            {
                makeUps.Add(makeUp);
                foreach (var previous in earlier.Where(item => item.Status == MakeUpStatus.Missed))
                {
                    makeUps.Update(previous);
                }

                enrollments.Update(enrollment);
                sheets.Update(missed!);

                return await SaveAsync(cancellationToken);
            },
            Result.FailureAsync);
    }

    /// <summary>Designates a class of the caller's session as equivalent to the missed one, and holds its place.</summary>
    /// <param name="makeUpId">The request.</param>
    /// <param name="host">The class designated.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the proposal was refused.</returns>
    public async Task<Result> ProposeAsync(Guid makeUpId, MakeUpClassRequest host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);

        var trainer = TrainerId.Create(caller.TrainerId);
        var makeUp = await makeUps.GetByIdAsync(MakeUpId.Create(makeUpId), cancellationToken);
        var session = await OwnTrainingSessionChange.FindOwnAsync(sessions, trainer, host.TrainingSessionId, cancellationToken);
        if (makeUp is null || session is null || session.TrainingId != makeUp.TrainingId
            || await enrollments.GetByIdAsync(makeUp.EnrollmentId, cancellationToken) is not { } enrollment)
        {
            return Missing();
        }

        // An earlier proposal nobody answered may still hold its place, here or in another session.
        var now = clock.GetUtcNow();
        var holder = await FindHolderAsync(makeUp, sessions, cancellationToken);
        var proposalResult = await EnrollmentDomainService.LapseMakeUp(holder, makeUp, now).MatchAsync(
            async () => await EnrollmentDomainService.ProposeMakeUpAsync(session, TrainingOccurrenceId.Create(host.TrainingOccurrenceId),
                makeUp, enrollment, trainer, enrollments, now, cancellationToken),
            Result.FailureAsync);

        return await proposalResult.MatchAsync(
            () =>
            {
                sessions.Update(session);

                return StageAndSaveAsync(makeUp, holder, cancellationToken);
            },
            Result.FailureAsync);
    }

    /// <summary>Refuses a request for a training the caller gives.</summary>
    /// <param name="makeUpId">The request.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the refusal was not taken.</returns>
    public async Task<Result> RefuseAsync(Guid makeUpId, CancellationToken cancellationToken)
    {
        var trainer = TrainerId.Create(caller.TrainerId);
        if (await makeUps.GetByIdAsync(MakeUpId.Create(makeUpId), cancellationToken) is not { } makeUp
            || (await sessions.GetByTrainingIdAsync(makeUp.TrainingId, cancellationToken))
                .All(session => session.TrainerId != trainer || session.Status != TrainingSessionStatus.Published))
        {
            return Missing();
        }

        var holder = await FindHolderAsync(makeUp, sessions, cancellationToken);

        return await EnrollmentDomainService.RefuseMakeUp(holder, makeUp, clock.GetUtcNow()).MatchAsync(
            () => StageAndSaveAsync(makeUp, holder, cancellationToken),
            Result.FailureAsync);
    }

    /// <summary>Confirms the class proposed to the caller, whose place was held for them.</summary>
    /// <param name="makeUpId">The proposal.</param>
    /// <param name="request">The date they read, the seat they choose and the short trip they accept.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the class was not confirmed.</returns>
    public async Task<Result> ConfirmAsync(Guid makeUpId, MakeUpConfirmationRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Two commitments of one account are taken one after the other (ENR-60).
        var participant = UserId.Create(caller.UserId);
        await using var commitmentLock = await sessions.LockCommitmentsAsync(participant, cancellationToken);
        if (await FindOwnAsync(makeUpId, participant, cancellationToken) is not var (makeUp, enrollment))
        {
            return Missing();
        }

        // Without a class there is nothing to confirm, and a class whose session is gone is lost.
        if (makeUp.Host is not { } designated
            || await sessions.GetEnrolledInAsync(designated.TrainingSessionId, cancellationToken) is not { } host)
        {
            return Result.Failure(MakeUpErrorCodes.Changed, "This request changed or was already answered. Review it again.");
        }

        var earlier = await makeUps.GetByAbsenceAsync(makeUp.EnrollmentId, makeUp.MissedOccurrenceId, cancellationToken);
        var hostSheets = await SheetsOfAsync(earlier, cancellationToken);
        var appointments = await sessions.GetAppointmentsAsync(
            participant, caller.IsTrainer ? TrainerId.Create(caller.TrainerId) : null, exceptSession: null, cancellationToken);
        var bookingResult = await DeliveryChoice.Create(request.Seat).MatchAsync(
            async seat => await EnrollmentDomainService.ConfirmMakeUpAsync(host, makeUp, enrollment, earlier, hostSheets,
                request.ExpectedStart, seat, appointments,
                TravelAcknowledgment.TryFrom(request.TravelAcknowledgment, out var accepted) ? accepted : null,
                enrollments, clock.GetUtcNow(), cancellationToken),
            Result.FailureAsync);

        return await bookingResult.MatchAsync(
            async () =>
            {
                makeUps.Update(makeUp);
                sessions.Update(host);
                var savedResult = await SaveAsync(cancellationToken);

                return await savedResult.MatchAsync(
                    async () =>
                    {
                        await commitmentLock.CommitAsync(cancellationToken);
                        return Result.Success();
                    },
                    Result.FailureAsync);
            },
            Result.FailureAsync);
    }

    /// <summary>Gives the caller's request, proposal or place up.</summary>
    /// <param name="makeUpId">The make-up.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when it was already canceled, or why it was refused.</returns>
    public async Task<Result> CancelAsync(Guid makeUpId, CancellationToken cancellationToken)
    {
        if (await FindOwnAsync(makeUpId, UserId.Create(caller.UserId), cancellationToken) is not var (makeUp, _))
        {
            return Missing();
        }

        var holder = await FindHolderAsync(makeUp, sessions, cancellationToken);

        return await EnrollmentDomainService.CancelMakeUp(holder, makeUp, clock.GetUtcNow()).MatchAsync(
            () => StageAndSaveAsync(makeUp, holder, cancellationToken),
            Result.FailureAsync);
    }

    /// <summary>
    /// Closes make-ups in the change that left them without a purpose, giving their places back.
    /// </summary>
    /// <param name="open">The make-ups to close.</param>
    /// <param name="makeUps">Where make-ups are staged.</param>
    /// <param name="sessions">Where the host sessions are found and staged.</param>
    /// <param name="now">The instant of that change.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>A task that completes once everything is staged; nothing is saved here.</returns>
    /// <exception cref="InvalidOperationException">A make-up refused to close: a defect, which aborts the save.</exception>
    internal static async Task CloseAsync(
        IEnumerable<MakeUp> open,
        IMakeUpRepository makeUps,
        ITrainingSessionRepository sessions,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        foreach (var makeUp in open)
        {
            var holder = await FindHolderAsync(makeUp, sessions, cancellationToken);
            EnrollmentDomainService.CloseMakeUp(holder, makeUp, now).Switch(
                () =>
                {
                    makeUps.Update(makeUp);
                    if (holder is not null && makeUp.Status == MakeUpStatus.Closed)
                    {
                        sessions.Update(holder);
                    }
                },
                errors => throw Refused(errors));
        }
    }

    /// <summary>Sends make-ups back to their trainer in the change that lost the class they named.</summary>
    /// <param name="host">The session that gave the class.</param>
    /// <param name="hosted">The proposals and the bookings of that class.</param>
    /// <param name="makeUps">Where make-ups are staged.</param>
    /// <param name="sessions">Where the session is staged, when a place nobody confirmed in time is given back.</param>
    /// <param name="now">The instant of that change.</param>
    /// <exception cref="InvalidOperationException">A make-up refused to open again: a defect, which aborts the save.</exception>
    internal static void Reopen(
        TrainingSession host,
        IEnumerable<MakeUp> hosted,
        IMakeUpRepository makeUps,
        ITrainingSessionRepository sessions,
        DateTimeOffset now)
    {
        foreach (var makeUp in hosted)
        {
            var lapsed = makeUp.Status.HasLapsed(makeUp.ConfirmBy, now);
            EnrollmentDomainService.ReopenMakeUp(host, makeUp, now).Switch(
                () =>
                {
                    makeUps.Update(makeUp);
                    if (lapsed)
                    {
                        sessions.Update(host);
                    }
                },
                errors => throw Refused(errors));
        }
    }

    /// <summary>The defect of a make-up that refused what became of the classes around it.</summary>
    /// <param name="errors">Why it refused.</param>
    /// <returns>The exception that aborts the save.</returns>
    internal static InvalidOperationException Refused(IReadOnlyErrorCollection errors)
        => new($"A make-up refused to follow its class: {string.Join(", ", errors.Select(error => error.ErrorCode))}.");

    // The session that keeps a place for the participant, whether they confirmed it or not yet.
    private static async Task<TrainingSession?> FindHolderAsync(
        MakeUp makeUp, ITrainingSessionRepository sessions, CancellationToken cancellationToken)
        => makeUp.Status == MakeUpStatus.Proposed || makeUp.Status == MakeUpStatus.Booked
            ? await sessions.GetEnrolledInAsync(makeUp.Host!.TrainingSessionId, cancellationToken)
            : null;

    private async Task<(MakeUp MakeUp, Enrollment Enrollment)?> FindOwnAsync(
        Guid makeUpId, UserId participant, CancellationToken cancellationToken)
        => await makeUps.GetByIdAsync(MakeUpId.Create(makeUpId), cancellationToken) is { } makeUp
           && await EnrollmentChange.FindOwnAsync(enrollments, participant, makeUp.EnrollmentId.Value, cancellationToken) is { } enrollment
            ? (makeUp, enrollment)
            : null;

    private async Task<IReadOnlyList<AttendanceSheet>> SheetsOfAsync(IReadOnlyList<MakeUp> earlier, CancellationToken cancellationToken)
    {
        List<AttendanceSheet> found = [];
        foreach (var occurrence in earlier.Select(makeUp => makeUp.Host?.TrainingOccurrenceId).OfType<TrainingOccurrenceId>().Distinct())
        {
            if (await sheets.GetByOccurrenceAsync(occurrence, cancellationToken) is { } sheet)
            {
                found.Add(sheet);
            }
        }

        return found;
    }

    private ValueTask<Result> StageAndSaveAsync(MakeUp makeUp, TrainingSession? holder, CancellationToken cancellationToken)
    {
        makeUps.Update(makeUp);
        if (holder is not null)
        {
            sessions.Update(holder);
        }

        return SaveAsync(cancellationToken);
    }

    private async ValueTask<Result> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return Result.Success();
        }
        catch (UniqueConstraintViolationException)
        {
            return Result.Failure(MakeUpErrorCodes.AlreadyOpen, "A make-up is already requested or booked for this class.");
        }
        catch (ConcurrencyConflictException)
        {
            return Result.Failure(ErrorCodes.ConcurrencyConflict,
                "The class or the request changed at the same time: somebody else may have taken the last place. Review it and try again.");
        }
    }

    private static Result Missing() => Result.Failure(ErrorCodes.NotFound, "Class or make-up not found.");
}
