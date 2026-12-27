using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;

/// <summary>
/// What a member does with their enrollments: enroll, change the seat held for one occurrence, withdraw,
/// and read them (ADR 0127, ADR 0142).
/// </summary>
public interface IEnrollmentApplicationService
{
    /// <summary>Request review of a mark on the caller’s enrollment.</summary>
    Task<Result> RequestAttendanceReviewAsync(Guid enrollmentId, Guid trainingOccurrenceId,
        AttendanceReviewRequest request, CancellationToken cancellationToken = default);

    /// <summary>Declare an absence before the occurrence starts.</summary>
    Task<Result> ReportAbsenceAsync(Guid enrollmentId, Guid trainingOccurrenceId, ReportAbsenceRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Retract a previously reported absence.</summary>
    Task<Result> RetractAbsenceAsync(Guid enrollmentId, Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default);

    /// <summary>Gets the caller’s active request and deadline.</summary>
    Task<WaitingListDto> GetWaitingEntryAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>Gets the seat held for the caller in a session of the training, or their oldest valid request.</summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>Their priority, or <see langword="null"/> when they have none.</returns>
    Task<WaitingPriorityDto?> GetWaitingPriorityAsync(Guid trainingId, CancellationToken cancellationToken = default);

    /// <summary>Accepts a specific invitation for the seat it offers.</summary>
    Task<Result<Guid>> EnrollFromOfferAsync(Guid trainingSessionId, Guid waitingEntryId, CancellationToken cancellationToken = default,
        string? travelAcknowledgment = null, string? offerRevision = null, string? prerequisitesReference = null);

    /// <summary>
    /// Reads what the caller confirms before taking a seat in a published session that takes newcomers (ADR 0203).
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The prerequisites the training states now, or none; a session that is unpublished or kept for its participants is not found.</returns>
    Task<Result<SessionPrerequisitesDto>> GetPrerequisitesAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>Removes the caller’s request, declining any offer.</summary>
    Task<Result> LeaveWaitingListAsync(Guid trainingSessionId, Guid waitingEntryId, CancellationToken cancellationToken = default);

    /// <summary>Requests a whole-session onsite place.</summary>
    Task<Result> JoinWaitingListAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Enrolls the caller in a published session, in the seat they ask for.
    /// </summary>
    /// <param name="request">The session and the seat.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The identifier of the enrollment, or why it was refused.</returns>
    Task<Result<Guid>> EnrollAsync(EnrollmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Declines one occurrence moved since the caller enrolled, keeping the others (ADR 0196).</summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="trainingOccurrenceId">The occurrence declined.</param>
    /// <param name="expectedStart">The new start the caller was shown.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused; somebody else's enrollment is not found.</returns>
    Task<Result> DeclineOccurrenceAsync(Guid enrollmentId, Guid trainingOccurrenceId, DateTimeOffset expectedStart,
        CancellationToken cancellationToken = default);

    /// <summary>Asks for a break from the caller's own enrollment, which changes nothing until it is approved (ADR 0199).</summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="request">The occurrences to miss and the one to come back for, as the caller read them.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused; somebody else's enrollment is not found.</returns>
    Task<Result> RequestBreakAsync(Guid enrollmentId, ParticipationBreakRequest request, CancellationToken cancellationToken = default);

    /// <summary>Takes back the caller's request while nobody has answered it (ADR 0199).</summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when it was already taken back, or why it was refused.</returns>
    Task<Result> RetractBreakAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>Brings the caller back for the occurrences of their break that have not begun (ADR 0199).</summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when nothing was left to give back, or why it was refused.</returns>
    Task<Result> ReturnFromBreakAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Shares the caller's practical needs for a session, in place of any they shared before (ADR 0202).
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="request">The needs chosen, and the consent.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused; somebody else's enrollment is not found.</returns>
    Task<Result> RequestAccommodationsAsync(Guid enrollmentId, AccommodationsRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the practical needs the caller shared for a session (ADR 0202).
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, also when nothing was shared; somebody else's enrollment is not found.</returns>
    Task<Result> DeleteAccommodationRequestAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>Permanently leaves an ongoing session.</summary>
    Task<Result> LeaveAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>Reconfirms the first class schedule for the caller's enrollment.</summary>
    Task<Result> ReconfirmAsync(Guid enrollmentId, Guid firstScheduleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Withdraws the caller from a session they enrolled in, before it begins.
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="refundExpected">
    /// Whether the caller was told they would be refunded. When they no longer would be, they keep
    /// their seat and decide again (FIN-29).
    /// </param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused; somebody else's enrollment is not found.</returns>
    Task<Result> WithdrawAsync(Guid enrollmentId, bool refundExpected = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the seat the caller holds for one occurrence of a session they enrolled in, until
    /// forty-eight hours before it starts (ADR 0142).
    /// </summary>
    /// <param name="enrollmentId">The caller's enrollment.</param>
    /// <param name="trainingOccurrenceId">The occurrence the change is for.</param>
    /// <param name="request">The seat asked for.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused; somebody else's enrollment is not found.</returns>
    Task<Result> ChangeSeatAsync(
        Guid enrollmentId,
        Guid trainingOccurrenceId,
        EnrollmentSeatRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one of the caller's enrollments.
    /// </summary>
    /// <param name="enrollmentId">The enrollment.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The enrollment; somebody else's is not found.</returns>
    Task<Result<EnrollmentDto>> GetByIdAsync(Guid enrollmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads one page of the caller's enrollments, newest first.
    /// </summary>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    Task<PagedResult<EnrollmentDto>> GetByCurrentParticipantAsync(PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Review the selected participant's sessions for an administrative decision.</summary>
    Task<PagedResult<DisciplineCaseDto>> GetDisciplineCasesAsync(
        Guid participantId, PageRequest paging, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
/// <remarks>
/// Member use cases act for the caller, read from <see cref="ICurrentUserService"/>: a member enrolls
/// and withdraws themselves and nobody else. The decisions are the domain's and the commit is the
/// shared <see cref="EnrollmentChange"/>, which the CQRS stack calls too.
/// </remarks>
/// <param name="trainingSessionRepository">Where sessions are found and staged.</param>
/// <param name="sheets">Evidence for the owner’s attendance statement.</param>
/// <param name="names">The name the member registered.</param>
/// <param name="enrollmentRepository">Where enrollments are found and staged.</param>
/// <param name="makeUpRepository">Where a make-up class proposed in the session gives way to the seat (ADR 0211).</param>
/// <param name="participantVerification">Whether the caller proved their address.</param>
/// <param name="currentUserService">The caller.</param>
/// <param name="timeProvider">The clock, read once per use case.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
/// <param name="trainingTitles">
/// What the Catalog calls a training: kept by a new enrollment (ADR 0185) and read with the
/// participant's enrollments (ADR 0128).
/// </param>
/// <param name="trainingPrerequisites">What the Catalog asks a participant to confirm (ADR 0203).</param>
/// <param name="trainingOffers">Which trainings anybody can still open in the catalog (ADR 0185).</param>
/// <param name="trainerPages">Which refusing trainers still have a public page (ADR 0208).</param>
/// <param name="accounts">Check the participant account before an administrative read.</param>
/// <param name="feedback">The surveys that invite the participant or have their answer (ADR 0220).</param>
/// <param name="waitingEntries">The caller’s private waiting request.</param>
/// <param name="makeUps">The classes the participant makes up in another session (ADR 0200).</param>
/// <param name="exclusions">Exclusion refunds for the participant.</param>
/// <param name="refunds">Refunds after cancellation or completion.</param>
public sealed class EnrollmentApplicationService(
    ITrainingSessionRepository trainingSessionRepository,
    IAttendanceSheetRepository sheets,
    IAccountNameStore names,
    IEnrollmentRepository enrollmentRepository,
    IMakeUpRepository makeUpRepository,
    IParticipantVerification participantVerification,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork,
    ITrainingTitleQuery trainingTitles,
    ITrainingPrerequisitesQuery trainingPrerequisites,
    ITrainingOfferQuery trainingOffers,
    ITrainerPublicPageQuery trainerPages,
    IExclusionRefundQuery exclusions,
    IEnrollmentRefundQuery refunds,
    IFeedbackInvitationQuery feedback,
    IWaitingEntryQuery waitingEntries,
    IMakeUpQuery makeUps,
    IAccountSearch accounts)
    : IEnrollmentApplicationService
{
    /// <inheritdoc />
    public async Task<Result<Guid>> EnrollAsync(EnrollmentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var enrollmentResult = await EnrollmentChange.EnrollAsync(
            trainingSessionRepository,
            enrollmentRepository,
            makeUpRepository,
            participantVerification,
            trainingTitles,
            trainingPrerequisites,
            unitOfWork,
            EnrollmentId.Generate(),
            request.TrainingSessionId,
            request.Seat,
            UserId.Create(currentUserService.UserId),
            currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null,
            timeProvider.GetUtcNow(),
            cancellationToken,
            transferFromEnrollmentId: request.TransferFromEnrollmentId,
            reviewedOffer: request.ReviewedOffer, travelAcknowledgment: request.TravelAcknowledgment,
            prerequisitesReference: request.PrerequisitesReference, refundExpected: request.RefundExpected);

        return enrollmentResult.Match(enrollment => Result<Guid>.Success(enrollment.Id.Value), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    public Task<Result> DeclineOccurrenceAsync(Guid enrollmentId, Guid trainingOccurrenceId, DateTimeOffset expectedStart,
        CancellationToken cancellationToken = default)
        => EnrollmentChange.DeclineOccurrenceAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            trainingOccurrenceId,
            expectedStart,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> RequestBreakAsync(
        Guid enrollmentId, ParticipationBreakRequest request, CancellationToken cancellationToken = default)
        => ParticipationBreakChange.RequestAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            request,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> RetractBreakAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
        => ParticipationBreakChange.RetractAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> ReturnFromBreakAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
        => ParticipationBreakChange.ReturnAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> RequestAccommodationsAsync(
        Guid enrollmentId, AccommodationsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return EnrollmentChange.RequestAccommodationsAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            accounts,
            enrollmentId,
            request.Needs,
            request.Consent,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> DeleteAccommodationRequestAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
        => EnrollmentChange.DeleteAccommodationRequestAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            UserId.Create(currentUserService.UserId),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> LeaveAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
        => EnrollmentChange.LeaveAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> ReconfirmAsync(Guid enrollmentId, Guid firstScheduleId, CancellationToken cancellationToken = default)
        => EnrollmentChange.ReconfirmAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            firstScheduleId,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> WithdrawAsync(Guid enrollmentId, bool refundExpected = false, CancellationToken cancellationToken = default)
        => EnrollmentChange.WithdrawAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            refundExpected,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> ChangeSeatAsync(
        Guid enrollmentId,
        Guid trainingOccurrenceId,
        EnrollmentSeatRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return EnrollmentChange.ChangeSeatAsync(
            trainingSessionRepository,
            enrollmentRepository,
            unitOfWork,
            enrollmentId,
            trainingOccurrenceId,
            request.Seat,
            UserId.Create(currentUserService.UserId),
            timeProvider.GetUtcNow(),
            cancellationToken,
            currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null,
            request.TravelAcknowledgment);
    }

    /// <inheritdoc />
    public async Task<Result<EnrollmentDto>> GetByIdAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        var enrollment = await EnrollmentChange.FindOwnAsync(
            enrollmentRepository, UserId.Create(currentUserService.UserId), enrollmentId, cancellationToken);

        var visible = enrollment is null ? null : await ReadAsync(enrollment, cancellationToken);
        return visible is null
            ? Result<EnrollmentDto>.Failure(ErrorCodes.NotFound, EnrollmentChange.EnrollmentNotFound(enrollmentId))
            : Result<EnrollmentDto>.Success(visible);
    }

    /// <inheritdoc />
    public async Task<PagedResult<EnrollmentDto>> GetByCurrentParticipantAsync(
        PageRequest paging,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);

        var now = timeProvider.GetUtcNow();
        var page = await enrollmentRepository.GetPageByParticipantAsync(
            UserId.Create(currentUserService.UserId), paging, now, cancellationToken);

        var sessions = await trainingSessionRepository.GetForEnrollmentsAsync(
            [.. page.Items.Select(enrollment => enrollment.TrainingSessionId).Distinct()], cancellationToken);

        var detailed = await page.Map(enrollment => enrollment.ToDto()).WithSessionsAsync(
            sessions.ToDictionary(session => session.Id.Value, session => session.ToEnrollmentSessionDto()),
            trainingTitles,
            trainingOffers,
            trainerPages,
            refunds,
            exclusions,
            now,
            cancellationToken);

        return await detailed.WithFeedbackAsync(feedback, now, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<PagedResult<DisciplineCaseDto>> GetDisciplineCasesAsync(
        Guid participantId, PageRequest paging, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);

        if (!await accounts.ExistsAsync(participantId, cancellationToken))
        {
            return new([], paging.Page, paging.PageSize, 0);
        }

        var now = timeProvider.GetUtcNow();
        var page = await enrollmentRepository.GetDisciplinePageByParticipantAsync(
            UserId.Create(participantId), paging, now, cancellationToken);
        var sessions = await trainingSessionRepository.GetForEnrollmentsAsync(
            [.. page.Items.Select(enrollment => enrollment.TrainingSessionId).Distinct()], cancellationToken);

        return await page.ToDisciplineCasesAsync(sessions, trainingTitles, exclusions, now, cancellationToken);
    }

    // One enrollment with its session and its training's title, as its participant reads it.
    private async Task<EnrollmentDto?> ReadAsync(Enrollment enrollment, CancellationToken cancellationToken)
    {
        var sessions = await trainingSessionRepository.GetForEnrollmentsAsync(
            [enrollment.TrainingSessionId], cancellationToken);

        var session = sessions.SingleOrDefault();
        var now = timeProvider.GetUtcNow();
        var end = enrollment.LeftAt ?? enrollment.WithdrawnAt ?? enrollment.RefusedAt ?? enrollment.ExcludedAt ?? enrollment.CanceledAt
            ?? session?.Occurrences.Max(occurrence => (DateTimeOffset?)occurrence.Schedule.EndsAt);
        if (end is null || ParticipantRetention.EnrollmentExpired(end.Value, now))
        {
            return null;
        }

        var read = await enrollment.ToDto().WithSessionAsync(
            session?.ToEnrollmentSessionDto(), trainingTitles, trainingOffers, trainerPages, refunds, exclusions, now,
            cancellationToken);
        var detail = await read.WithFeedbackAsync(feedback, now, cancellationToken);
        if (!detail.NeedsAttendanceSheets(now))
        {
            return detail.WithParticipation([], now);
        }

        var evidence = await sheets.GetBySessionAsync(enrollment.TrainingSessionId, cancellationToken);
        var participation = detail.WithParticipation(evidence, now)
            .WithMakeUps(await makeUps.GetByEnrollmentAsync(detail.Id, now, cancellationToken), evidence, now);
        return participation.CanHaveStatement(now)
            ? await participation.WithStatementAsync(evidence, names, currentUserService.UserId, now, cancellationToken)
            : participation;
    }

    /// <inheritdoc />
    public Task<Result> JoinWaitingListAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
        => EnrollmentChange.ChangeWaitingListAsync(
            trainingSessionRepository, enrollmentRepository, participantVerification, unitOfWork,
            new WaitingListRequest(trainingSessionId, null,
                UserId.Create(currentUserService.UserId),
                currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null),
            timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<Result> LeaveWaitingListAsync(Guid trainingSessionId, Guid waitingEntryId, CancellationToken cancellationToken = default)
        => EnrollmentChange.ChangeWaitingListAsync(
            trainingSessionRepository, enrollmentRepository, participantVerification, unitOfWork,
            new WaitingListRequest(trainingSessionId, waitingEntryId,
                UserId.Create(currentUserService.UserId),
                currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null),
            timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<Guid>> EnrollFromOfferAsync(Guid trainingSessionId, Guid waitingEntryId, CancellationToken cancellationToken = default,
        string? travelAcknowledgment = null, string? offerRevision = null, string? prerequisitesReference = null)
    {
        var enrollmentResult = await EnrollmentChange.EnrollAsync(
            trainingSessionRepository, enrollmentRepository, makeUpRepository, participantVerification, trainingTitles, trainingPrerequisites, unitOfWork,
            EnrollmentId.Generate(), trainingSessionId, "Onsite",
            UserId.Create(currentUserService.UserId),
            currentUserService.IsTrainer ? TrainerId.Create(currentUserService.TrainerId) : null,
            timeProvider.GetUtcNow(), cancellationToken, WaitingEntryId.Create(waitingEntryId),
            reviewedOffer: offerRevision, travelAcknowledgment: travelAcknowledgment,
            prerequisitesReference: prerequisitesReference);

        return enrollmentResult.Match(enrollment => Result<Guid>.Success(enrollment.Id.Value), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    public async Task<Result<SessionPrerequisitesDto>> GetPrerequisitesAsync(
        Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var session = await trainingSessionRepository.GetPublishedAsync(TrainingSessionId.Create(trainingSessionId), cancellationToken);
        if (session is null || session.KeptForItsParticipants)
        {
            return Result<SessionPrerequisitesDto>.Failure(ErrorCodes.NotFound, EnrollmentChange.SessionNotFound(trainingSessionId));
        }

        var prerequisites = await StatedPrerequisitesFactory.FromTheTrainingAsync(
            trainingPrerequisites, session.TrainingId.Value, cancellationToken);

        return Result<SessionPrerequisitesDto>.Success(prerequisites.ToDto());
    }

    /// <inheritdoc />
    public Task<WaitingListDto> GetWaitingEntryAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
        => waitingEntries.GetWaitingListAsync(trainingSessionId, currentUserService.UserId, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<WaitingPriorityDto?> GetWaitingPriorityAsync(Guid trainingId, CancellationToken cancellationToken = default)
        => waitingEntries.GetPriorityAsync(trainingId, currentUserService.UserId, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<Result> ReportAbsenceAsync(Guid enrollmentId, Guid trainingOccurrenceId, ReportAbsenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return AbsenceChange.ChangeAsync(trainingSessionRepository, enrollmentRepository, unitOfWork, enrollmentId,
            trainingOccurrenceId, UserId.Create(currentUserService.UserId), request, timeProvider.GetUtcNow(), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> RetractAbsenceAsync(Guid enrollmentId, Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
        => AbsenceChange.ChangeAsync(trainingSessionRepository, enrollmentRepository, unitOfWork, enrollmentId,
            trainingOccurrenceId, UserId.Create(currentUserService.UserId), null, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<Result> RequestAttendanceReviewAsync(Guid enrollmentId, Guid trainingOccurrenceId,
        AttendanceReviewRequest request, CancellationToken cancellationToken = default)
        => AttendanceReviewChange.RequestAsync(enrollmentRepository, sheets, unitOfWork, enrollmentId,
            trainingOccurrenceId, UserId.Create(currentUserService.UserId), request, timeProvider.GetUtcNow(), cancellationToken);
}
