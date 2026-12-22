using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.AttendanceServices;

/// <summary>
/// A trainer can open and read the attendance sheet for each occurrence, mark attendance
/// and declare whether the occurrence was given (ADR 0145).
/// </summary>
public interface IAttendanceApplicationService
{
    /// <summary>Decide a pending challenge.</summary>
    Task<Result> DecideAttendanceReviewAsync(Guid enrollmentId, Guid trainingOccurrenceId,
        AttendanceDecisionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Read unresolved attendance challenges and escalations.</summary>
    Task<PagedResult<PendingReviewDto>> GetPendingReviewsAsync(PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Read pending requests as an administrator.</summary>
    Task<PagedResult<AbsenceReportDto>> GetPendingAbsencesAsync(PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Read advance warnings for the assigned occurrence.</summary>
    Task<PagedResult<AbsenceReportDto>?> GetAbsenceReportsAsync(Guid trainingSessionId,
        Guid trainingOccurrenceId, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Decide a pending request for justification.</summary>
    Task<Result> ReviewAbsenceAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        ReviewAbsenceRequest request, CancellationToken cancellationToken = default);

    /// <summary>Add a private observation to a marked entry on the caller's sheet.</summary>
    Task<Result> RecordObservationAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        AttendanceObservationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Read the caller's session evaluations.</summary>
    Task<Result<SessionEvaluationsDto>> GetEvaluationsAsync(Guid trainingSessionId, CancellationToken cancellationToken = default);

    /// <summary>Write or amend an attendee's evaluation.</summary>
    Task<Result> EvaluateAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        EvaluationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the sheet of one occurrence of the caller's session, for the caller to take.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>
    /// Success, also when the sheet was already open; <see cref="ErrorCodes.NotFound"/> when the
    /// caller has no such session or it no such occurrence; or why the sheet cannot be opened yet.
    /// </returns>
    Task<Result> OpenSheetAsync(Guid trainingSessionId, Guid trainingOccurrenceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes, or takes again, the mark of one participant.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="enrollmentId">The enrollment the mark is about.</param>
    /// <param name="request">The mark.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, <see cref="ErrorCodes.NotFound"/> when the caller has no such open sheet, or why it was refused.</returns>
    Task<Result> RecordMarkAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        Guid enrollmentId,
        AttendanceMarkRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes the sheet, which attests that the occurrence was given.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, <see cref="ErrorCodes.NotFound"/> when the caller has no such open sheet, or why it was refused.</returns>
    Task<Result> CloseSheetAsync(Guid trainingSessionId, Guid trainingOccurrenceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Declares that the occurrence was not given.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="request">Why, and what the trainer adds.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, <see cref="ErrorCodes.NotFound"/> when the caller has no such open sheet, or why it was refused.</returns>
    Task<Result> DeclareOccurrenceNotGivenAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        OccurrenceNotGivenRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the sheet of one occurrence of the caller's session.
    /// </summary>
    /// <param name="trainingSessionId">The session.</param>
    /// <param name="trainingOccurrenceId">The occurrence.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The sheet; <see cref="ErrorCodes.NotFound"/> when the caller has none for that occurrence.</returns>
    Task<Result<AttendanceSheetDto>> GetSheetAsync(Guid trainingSessionId, Guid trainingOccurrenceId, CancellationToken cancellationToken = default);

    /// <summary>Declare how many minutes of an interrupted occurrence were taught.</summary>
    Task<Result> DeclareTaughtMinutesAsync(Guid trainingSessionId, Guid trainingOccurrenceId,
        DeclareTaughtMinutesRequest request, CancellationToken cancellationToken = default);

    /// <summary>Record times for one participant.</summary>
    Task<Result> RecordTimeAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        AttendanceTimeRequest request, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
/// <remarks>
/// Every use case acts for the caller, read from <see cref="ICurrentUserService"/>, and only on their
/// own sessions (ADR 0122). The decisions are the sheet's and the guard and the commit are the shared
/// <see cref="AttendanceChange"/>, which the CQRS stack calls too.
/// </remarks>
/// <param name="trainingSessionRepository">Where sessions are found.</param>
/// <param name="enrollmentRepository">Where the participants of a session are found.</param>
/// <param name="sheetRepository">Where sheets are found and staged.</param>
/// <param name="makeUpRepository">Where the guests of a class are found (ADR 0200).</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, read once per use case.</param>
/// <param name="unitOfWork">Scheduling's unit of work (ADR 0114).</param>
/// <param name="accountNames">Where a participant's name is read.</param>
/// <param name="absenceLookup">Administrative review queue.</param>
public sealed class AttendanceApplicationService(
    ITrainingSessionRepository trainingSessionRepository,
    IEnrollmentRepository enrollmentRepository,
    IAttendanceSheetRepository sheetRepository,
    IMakeUpRepository makeUpRepository,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider,
    ISchedulingUnitOfWork unitOfWork,
    IAccountNameStore accountNames,
    IAttendanceLookupRepository absenceLookup)
    : IAttendanceApplicationService
{
    /// <inheritdoc />
    public Task<Result> OpenSheetAsync(Guid trainingSessionId, Guid trainingOccurrenceId, CancellationToken cancellationToken = default)
        => AttendanceChange.OpenAsync(
            trainingSessionRepository,
            enrollmentRepository,
            sheetRepository,
            makeUpRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            trainingOccurrenceId,
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> RecordMarkAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        Guid enrollmentId,
        AttendanceMarkRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return AttendanceChange.RecordMarkAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            trainingOccurrenceId,
            enrollmentId,
            UserId.Create(currentUserService.UserId),
            request.Mark,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> CloseSheetAsync(Guid trainingSessionId, Guid trainingOccurrenceId, CancellationToken cancellationToken = default)
        => AttendanceChange.CloseAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            trainingOccurrenceId,
            timeProvider.GetUtcNow(),
            cancellationToken);

    /// <inheritdoc />
    public Task<Result> DeclareOccurrenceNotGivenAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        OccurrenceNotGivenRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return AttendanceChange.DeclareNotGivenAsync(
            trainingSessionRepository,
            sheetRepository,
            unitOfWork,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            trainingOccurrenceId,
            request.Cause,
            request.Note,
            timeProvider.GetUtcNow(),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<AttendanceSheetDto>> GetSheetAsync(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        CancellationToken cancellationToken = default)
    {
        var sheet = await AttendanceChange.FindOwnAsync(
            trainingSessionRepository,
            sheetRepository,
            TrainerId.Create(currentUserService.TrainerId),
            trainingSessionId,
            trainingOccurrenceId,
            cancellationToken);

        if (sheet is null)
        {
            return Result<AttendanceSheetDto>.Failure(
                ErrorCodes.NotFound, AttendanceChange.NotFound(trainingSessionId, trainingOccurrenceId));
        }

        var enrollments = await enrollmentRepository.GetParticipantsBySessionAsync(sheet.TrainingSessionId, cancellationToken);

        var guests = await enrollmentRepository.GetGuestsAsync(sheet.Guests(), cancellationToken);

        var history = sheet.HasConfirmedAbsences()
            ? await sheetRepository.GetBySessionAsync(sheet.TrainingSessionId, cancellationToken)
            : [];

        return Result<AttendanceSheetDto>.Success(await sheet.ToDtoAsync([.. enrollments, .. guests], history, accountNames, timeProvider.GetUtcNow(), cancellationToken));
    }

    /// <inheritdoc />
    public Task<Result> EvaluateAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        EvaluationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return AttendanceChange.EvaluateAsync(trainingSessionRepository, sheetRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), trainingSessionId, trainingOccurrenceId, enrollmentId,
            request.Score, request.Comment, request.Motives, timeProvider.GetUtcNow(), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<SessionEvaluationsDto>> GetEvaluationsAsync(Guid trainingSessionId, CancellationToken cancellationToken = default)
    {
        var trainerId = TrainerId.Create(currentUserService.TrainerId);
        var session = await OwnTrainingSessionChange.FindTeachingAsync(trainingSessionRepository,
            trainerId, trainingSessionId, null, cancellationToken);
        if (session is null)
        {
            return Result<SessionEvaluationsDto>.Failure(ErrorCodes.NotFound, "Session not found.");
        }

        var sheets = await sheetRepository.GetBySessionAsync(session.Id, cancellationToken);
        var enrollments = await enrollmentRepository.GetParticipantsBySessionAsync(session.Id, cancellationToken);
        return Result<SessionEvaluationsDto>.Success(await sheets.Where(sheet => sheet.TrainerId == trainerId).ToList().ToEvaluationsAsync(
            enrollments, session.Status, accountNames, timeProvider.GetUtcNow(), cancellationToken));
    }

    /// <inheritdoc />
    public Task<Result> RecordObservationAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        AttendanceObservationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return AttendanceChange.RecordObservationAsync(trainingSessionRepository, sheetRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), trainingSessionId, trainingOccurrenceId, enrollmentId,
            request.Text, timeProvider.GetUtcNow(), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> DeclareTaughtMinutesAsync(Guid trainingSessionId, Guid trainingOccurrenceId,
        DeclareTaughtMinutesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return AttendanceChange.DeclareTaughtMinutesAsync(trainingSessionRepository, sheetRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), trainingSessionId, trainingOccurrenceId, request.Minutes,
            UserId.Create(currentUserService.UserId), timeProvider.GetUtcNow(), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<PagedResult<AbsenceReportDto>?> GetAbsenceReportsAsync(Guid trainingSessionId,
        Guid trainingOccurrenceId, PageRequest paging, CancellationToken cancellationToken = default)
    {
        var sessionId = TrainingSessionId.Create(trainingSessionId);
        var trainer = TrainerId.Create(currentUserService.TrainerId);
        var session = await OwnTrainingSessionChange.FindTeachingAsync(
            trainingSessionRepository, trainer, trainingSessionId, trainingOccurrenceId, cancellationToken);
        var day = AbsenceProjections.AssignedDay(session, TrainingOccurrenceId.Create(trainingOccurrenceId), trainer);
        if (day is null)
        {
            return null;
        }

        var confirmed = await enrollmentRepository.GetConfirmedBySessionAsync(sessionId, cancellationToken);
        return await AbsenceProjections.ReportsAsync(sessionId, day, confirmed, accountNames, timeProvider.GetUtcNow(), paging, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> ReviewAbsenceAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        ReviewAbsenceRequest request, CancellationToken cancellationToken = default)
        => AbsenceChange.ReviewAsync(trainingSessionRepository, enrollmentRepository, unitOfWork,
            trainingSessionId, trainingOccurrenceId, enrollmentId, currentUserService,
            request, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<PagedResult<AbsenceReportDto>> GetPendingAbsencesAsync(PageRequest paging, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);
        return currentUserService.CanActForCenter
            ? absenceLookup.GetPendingAbsencesAsync(timeProvider.GetUtcNow(), cancellationToken)
                .PendingAsync(paging, accountNames, cancellationToken)
            : Task.FromResult(new PagedResult<AbsenceReportDto>([], paging.Page, paging.PageSize, 0));
    }

    /// <inheritdoc />
    public Task<PagedResult<PendingReviewDto>> GetPendingReviewsAsync(PageRequest paging, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paging);
        return currentUserService.CanActForCenter
            ? absenceLookup.GetPendingReviewsAsync(timeProvider.GetUtcNow(), cancellationToken)
                .PendingReviewsAsync(paging, accountNames, cancellationToken)
            : Task.FromResult(new PagedResult<PendingReviewDto>([], paging.Page, paging.PageSize, 0));
    }

    /// <inheritdoc />
    public Task<Result> DecideAttendanceReviewAsync(Guid enrollmentId, Guid trainingOccurrenceId,
        AttendanceDecisionRequest request, CancellationToken cancellationToken = default)
        => AdministrativeAttendanceChange.DecideAsync(sheetRepository, unitOfWork, enrollmentId,
            trainingOccurrenceId, currentUserService, request, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<Result> RecordTimeAsync(Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId,
        AttendanceTimeRequest request, CancellationToken cancellationToken = default)
        => AttendanceChange.RecordTimeAsync(trainingSessionRepository, sheetRepository, unitOfWork,
            TrainerId.Create(currentUserService.TrainerId), trainingSessionId, trainingOccurrenceId, enrollmentId,
            UserId.Create(currentUserService.UserId), request, timeProvider.GetUtcNow(), cancellationToken);
}
