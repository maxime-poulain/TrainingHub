using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Decide;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetByStatus;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.GetFoundAuthor;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.Report;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.CommentReports.SearchAuthor;
using TrainingHub.Shared.Scheduling.Api.Contracts.CommentReports;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Delete;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.GetByEnrollmentId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.Give;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackRights.GetByCurrentMember;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetByTrainingSessionId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackSurveys.GetPage;
using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Confirm;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetByCurrentTrainer;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetClasses;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Propose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Refuse;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Declare;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetPage;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Lift;
using TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;
using TrainingHub.Shared.Scheduling.Api.Contracts.RoomClosures;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeleteAccommodations;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestAccommodations;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.PersonalCalendars.GetByCurrentMember;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Absences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTime;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordTime;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Absences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetPrerequisites;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingEntry;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetWaitingPriority;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.LeaveWaitingList;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.JoinWaitingList;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GetAccommodations;
using TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Propose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.ChangeVenue;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Postpone;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.GiveUp;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.RequestReturn;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.TakeBack;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Answer;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Get;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.AddOccurrences;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetOccurrencePreview;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTaughtMinutes;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareTaughtMinutes;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareNotGiven;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetByOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.EvaluateParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetSessionEvaluations;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordObservation;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ChangeSeat;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeclineOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetByCurrentParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Leave;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Reconfirm;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RetractParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ReturnFromParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Withdraw;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.DecideParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.OfferedSessions.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainerId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Reviews.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeOccurrenceSchedule;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangePrice;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Discard;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetByTrainingId;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ExcludeEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordReprimand;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordExclusionDocument;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.CorrectReprimand;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ReinstateEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RefuseEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RemoveOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RescheduleOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.InviteAfterClose;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Unpublish;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.ChangeUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.CreateUnavailability;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.GetByCurrentTrainer;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.RemoveUnavailability;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;
using TrainingHub.Shared.Api.Contracts.Mappings;
using TrainingHub.Shared.Api.Contracts.Pagination;
using TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Api.Mappings;

/// <summary>
/// Turns Scheduling's request contracts into the commands and queries of this stack.
/// </summary>
/// <remarks>
/// It lives in the API project because it is the only place that knows both sides, and it is the
/// one place of the boundary that names a command or a query: the controllers name none.
/// </remarks>
public static class HttpToApplicationMappings
{
    /// <summary>Map the private invitation the session owner authorized.</summary>
    public static InviteAfterCloseCommand ToInviteAfterCloseCommand(
        Guid trainingSessionId, LateInvitationHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new InviteAfterCloseCommand
        {
            TrainingSessionId = trainingSessionId,
            MemberId = request.MemberId,
            Remote = request.Remote
        };
    }

    /// <summary>Scopes the preview to the session in the route.</summary>
    public static GetOccurrencePreviewByTrainingSessionIdQuery ToQuery(
        this OccurrencePreviewHttpRequest request, Guid trainingSessionId)
        => new(trainingSessionId, request.ToApplicationRequest());

    /// <summary>Confirms the explicit schedules of the session in the route.</summary>
    public static AddTrainingOccurrencesCommand ToCommand(
        this AddTrainingOccurrencesHttpRequest request, Guid trainingSessionId)
        => new(trainingSessionId, request.ToApplicationRequest());

    /// <summary>Queries the caller's own calendar.</summary>
    public static GetTrainerCalendarByCurrentTrainerQuery ToGetTrainerCalendarByCurrentTrainerQuery() => new();

    /// <summary>Declares a period of unavailability.</summary>
    public static CreateUnavailabilityCommand ToCommand(this UnavailabilityHttpRequest request, byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new CreateUnavailabilityCommand
        {
            ExpectedVersion = expectedVersion,
            StartDay = request.StartDay.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndDay = request.EndDay.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault()
        };
    }

    /// <summary>Revises a declaration on the caller's calendar.</summary>
    public static ChangeUnavailabilityCommand ToCommand(
        this UnavailabilityHttpRequest request, Guid id, byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new ChangeUnavailabilityCommand
        {
            UnavailabilityId = id,
            ExpectedVersion = expectedVersion,
            StartDay = request.StartDay.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndDay = request.EndDay.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault()
        };
    }

    /// <summary>Removes the caller's declaration.</summary>
    public static RemoveUnavailabilityCommand ToRemoveUnavailabilityCommand(Guid id, byte[] expectedVersion)
        => new() { UnavailabilityId = id, ExpectedVersion = expectedVersion };

    /// <summary>
    /// Builds the command that starts a session. The identifier of the session is minted with it.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The command.</returns>
    public static CreateTrainingSessionCommand ToCommand(this CreateTrainingSessionHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new CreateTrainingSessionCommand { TrainingId = request.TrainingId };
    }

    /// <summary>
    /// Builds the command that plans an occurrence. The session comes from the route, and the
    /// identifier of the occurrence is minted with the command.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The command.</returns>
    public static PlanTrainingOccurrenceCommand ToCommand(
        this PlanTrainingOccurrenceHttpRequest request,
        Guid trainingSessionId)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The contract declares the three required, so model validation has already refused a
        // request that left one out: the defaults below are never what a caller meant.
        return new PlanTrainingOccurrenceCommand
        {
            TrainingSessionId = trainingSessionId,
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault()
        };
    }

    /// <summary>
    /// Builds the query that reads one of the caller's sessions.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The query.</returns>
    public static GetTrainingSessionByIdQuery ToGetTrainingSessionByIdQuery(Guid trainingSessionId) =>
        new(trainingSessionId);

    /// <summary>
    /// Builds the command that offers one of the caller's sessions for enrollment.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The command.</returns>
    public static PublishTrainingSessionCommand ToPublishTrainingSessionCommand(Guid trainingSessionId) =>
        new() { TrainingSessionId = trainingSessionId };

    /// <summary>
    /// Builds the command that takes one of the caller's sessions back to a draft.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The command.</returns>
    public static UnpublishTrainingSessionCommand ToUnpublishTrainingSessionCommand(Guid trainingSessionId) =>
        new() { TrainingSessionId = trainingSessionId };

    /// <summary>
    /// Builds the command that discards a draft.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The command.</returns>
    public static DiscardTrainingSessionCommand ToDiscardTrainingSessionCommand(Guid trainingSessionId) =>
        new() { TrainingSessionId = trainingSessionId };

    /// <summary>Record a reprimand without ending the enrollment.</summary>
    public static RecordReprimandCommand ToRecordReprimandCommand(
        this RecordReprimandHttpRequest request, Guid trainingSessionId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new RecordReprimandCommand
        {
            TrainingSessionId = trainingSessionId,
            EnrollmentId = enrollmentId,
            Severity = request.Severity,
            Justification = request.Justification
        };
    }

    /// <summary>Record a meeting, signature or refusal.</summary>
    public static RecordExclusionDocumentCommand ToRecordExclusionDocumentCommand(
        this ExclusionDocumentHttpRequest request, Guid trainingSessionId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new RecordExclusionDocumentCommand
        {
            TrainingSessionId = trainingSessionId,
            EnrollmentId = enrollmentId,
            Action = request.Action
        };
    }

    /// <summary>Correct a reprimand as an administrator.</summary>
    public static CorrectReprimandCommand ToCorrectReprimandCommand(
        this CorrectReprimandHttpRequest request, Guid trainingSessionId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new CorrectReprimandCommand
        {
            TrainingSessionId = trainingSessionId,
            EnrollmentId = enrollmentId,
            Index = request.Index,
            Justification = request.Justification
        };
    }

    /// <summary>Correct an exclusion as an administrator.</summary>
    public static ReinstateEnrollmentCommand ToReinstateEnrollmentCommand(
        this DisciplineCorrectionHttpRequest request, Guid trainingSessionId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new ReinstateEnrollmentCommand
        {
            TrainingSessionId = trainingSessionId,
            EnrollmentId = enrollmentId,
            Justification = request.Justification
        };
    }

    /// <summary>Exclude a participant from a session in progress.</summary>
    public static ExcludeEnrollmentCommand ToExcludeEnrollmentCommand(
        this ExcludeEnrollmentHttpRequest request, Guid trainingSessionId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new ExcludeEnrollmentCommand
        {
            TrainingSessionId = trainingSessionId,
            EnrollmentId = enrollmentId,
            Motive = request.Motive,
            Explanation = request.Explanation
        };
    }

    /// <summary>Combines the identifiers on the route with the trainer's reason.</summary>
    public static RefuseEnrollmentCommand ToRefuseEnrollmentCommand(
        this RefuseEnrollmentHttpRequest request, Guid trainingSessionId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new RefuseEnrollmentCommand
        {
            TrainingSessionId = trainingSessionId,
            EnrollmentId = enrollmentId,
            Motive = request.Motive,
            Explanation = request.Explanation
        };
    }

    /// <summary>
    /// Builds the command that cancels a session, for the cause the trainer chose.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The command.</returns>
    public static CancelTrainingSessionCommand ToCancelTrainingSessionCommand(
        this CancelTrainingSessionHttpRequest request,
        Guid trainingSessionId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new CancelTrainingSessionCommand
        {
            TrainingSessionId = trainingSessionId,
            Cause = request.Cause,
            Note = request.Note
        };
    }

    /// <summary>
    /// Builds the command that says how a session is delivered.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="expectedVersion">The version the caller sent in <c>If-Match</c>.</param>
    /// <returns>The command.</returns>
    public static ChangeTrainingSessionDeliveryCommand ToCommand(
        this ChangeTrainingSessionDeliveryHttpRequest request,
        Guid trainingSessionId,
        byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new ChangeTrainingSessionDeliveryCommand
        {
            TrainingSessionId = trainingSessionId,
            Mode = request.Mode,
            Place = request.Place?.ToParts(),
            OnsiteCapacity = request.OnsiteCapacity,
            RemoteRoom = request.RemoteRoom?.ToParts(),
            ExpectedVersion = expectedVersion
        };
    }

    /// <summary>
    /// Builds the command that says when a session can be enrolled in.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="expectedVersion">The version the caller sent in <c>If-Match</c>.</param>
    /// <returns>The command.</returns>
    public static ChangeTrainingSessionEnrollmentPeriodCommand ToCommand(
        this ChangeTrainingSessionEnrollmentPeriodHttpRequest request,
        Guid trainingSessionId,
        byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Required by the contract, so model validation has already refused a missing one.
        return new ChangeTrainingSessionEnrollmentPeriodCommand
        {
            TrainingSessionId = trainingSessionId,
            OpensOn = request.OpensOn.GetValueOrDefault(),
            OpensAt = request.OpensAt.GetValueOrDefault(),
            ClosesOn = request.ClosesOn.GetValueOrDefault(),
            ClosesAt = request.ClosesAt.GetValueOrDefault(),
            ExpectedVersion = expectedVersion
        };
    }

    /// <summary>
    /// Builds the command that sets a session's minimum number of participants.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="expectedVersion">The version the caller sent in <c>If-Match</c>.</param>
    /// <returns>The command.</returns>
    public static ChangeTrainingSessionMinimumParticipantsCommand ToCommand(
        this ChangeTrainingSessionMinimumParticipantsHttpRequest request,
        Guid trainingSessionId,
        byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Required by the contract, so model validation has already refused a missing one.
        return new ChangeTrainingSessionMinimumParticipantsCommand
        {
            TrainingSessionId = trainingSessionId,
            MinimumParticipants = request.MinimumParticipants.GetValueOrDefault(),
            ExpectedVersion = expectedVersion
        };
    }

    /// <summary>
    /// Builds the command that moves an occurrence by an ordinary edit.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="expectedVersion">The version the caller sent in <c>If-Match</c>.</param>
    /// <returns>The command.</returns>
    public static ChangeTrainingOccurrenceScheduleCommand ToCommand(
        this ChangeTrainingOccurrenceScheduleHttpRequest request,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Required by the contract, so model validation has already refused a missing one.
        return new ChangeTrainingOccurrenceScheduleCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault(),
            ExpectedVersion = expectedVersion
        };
    }

    /// <summary>
    /// Builds the command that removes an occurrence.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="expectedVersion">The version the caller sent in <c>If-Match</c>.</param>
    /// <returns>The command.</returns>
    public static RemoveTrainingOccurrenceCommand ToRemoveTrainingOccurrenceCommand(
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        byte[] expectedVersion) =>
        new()
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            ExpectedVersion = expectedVersion
        };

    /// <summary>
    /// Builds the command that reschedules an occurrence.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <returns>The command.</returns>
    public static RescheduleTrainingOccurrenceCommand ToCommand(
        this RescheduleTrainingOccurrenceHttpRequest request,
        Guid trainingSessionId,
        Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new RescheduleTrainingOccurrenceCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault(),
            Reason = request.Reason,
            Note = request.Note
        };
    }

    /// <summary>
    /// Builds the command that sets what a seat in a session costs.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="expectedVersion">The version the caller sent in <c>If-Match</c>.</param>
    /// <returns>The command.</returns>
    public static ChangeTrainingSessionPriceCommand ToCommand(
        this ChangeTrainingSessionPriceHttpRequest request,
        Guid trainingSessionId,
        byte[] expectedVersion)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Required by the contract, so model validation has already refused a missing one.
        return new ChangeTrainingSessionPriceCommand
        {
            TrainingSessionId = trainingSessionId,
            AmountExcludingVat = request.AmountExcludingVat.GetValueOrDefault(),
            VatRate = request.VatRate.GetValueOrDefault(),
            ExpectedVersion = expectedVersion
        };
    }
    /// <summary>
    /// Builds the query that reads one page of the participants of one of the caller's sessions.
    /// </summary>
    /// <param name="pagination">The page the caller asked for.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <returns>The query.</returns>
    public static GetParticipantsByTrainingSessionIdQuery ToGetParticipantsByTrainingSessionIdQuery(
        this PaginationHttpRequest pagination,
        Guid trainingSessionId) =>
        new() { TrainingSessionId = trainingSessionId, Paging = pagination.ToPageRequest() };

    /// <summary>
    /// Builds the command that enrolls the caller in a session. The enrollment's identifier is minted
    /// with the command, so the controller can answer its address.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The command.</returns>
    public static EnrollInTrainingSessionCommand ToCommand(this EnrollInTrainingSessionHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new EnrollInTrainingSessionCommand
        {
            TrainingSessionId = request.TrainingSessionId,
            Seat = request.Seat,
            TravelAcknowledgment = request.TravelAcknowledgment,
            TransferFromEnrollmentId = request.TransferFromEnrollmentId,
            ReviewedOffer = request.ReviewedOffer,
            RefundExpected = request.RefundExpected,
            PrerequisitesReference = request.PrerequisitesReference
        };
    }

    /// <summary>
    /// Builds the command that changes the seat the caller holds for one occurrence.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <returns>The command.</returns>
    public static ChangeEnrollmentSeatCommand ToCommand(
        this ChangeEnrollmentSeatHttpRequest request,
        Guid enrollmentId,
        Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new ChangeEnrollmentSeatCommand
        {
            EnrollmentId = enrollmentId,
            TrainingOccurrenceId = trainingOccurrenceId,
            Seat = request.Seat,
            TravelAcknowledgment = request.TravelAcknowledgment
        };
    }

    /// <summary>Builds the command that declines one occurrence at the start the caller was shown.</summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <returns>The command.</returns>
    public static DeclineOccurrenceCommand ToDeclineOccurrenceCommand(
        this DeclineOccurrenceHttpRequest request, Guid enrollmentId, Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new DeclineOccurrenceCommand(enrollmentId, trainingOccurrenceId, request.ExpectedStart);
    }

    /// <summary>Builds a command to leave a session after it starts.</summary>
    public static LeaveEnrollmentCommand ToLeaveEnrollmentCommand(Guid enrollmentId) =>
        new(enrollmentId);

    /// <summary>
    /// Builds the command that withdraws the caller from a session.
    /// </summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <param name="refundExpected">Whether the caller was told they would be refunded.</param>
    /// <returns>The command.</returns>
    public static WithdrawEnrollmentCommand ToWithdrawEnrollmentCommand(Guid enrollmentId, bool refundExpected) =>
        new(enrollmentId, refundExpected);

    /// <summary>
    /// Builds the query that reads one of the caller's enrollments.
    /// </summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <returns>The query.</returns>
    public static GetEnrollmentByIdQuery ToGetEnrollmentByIdQuery(Guid enrollmentId) =>
        new(enrollmentId);

    /// <summary>
    /// Builds the query that reads one page of the caller's enrollments.
    /// </summary>
    /// <param name="pagination">The page the caller asked for.</param>
    /// <returns>The query.</returns>
    /// <remarks>
    /// Paging and nothing else: whose enrollments these are is the handler's to resolve from the
    /// authenticated caller.
    /// </remarks>
    public static GetEnrollmentsByCurrentParticipantQuery ToGetEnrollmentsByCurrentParticipantQuery(
        this PaginationHttpRequest pagination) =>
        new() { Paging = pagination.ToPageRequest() };
    /// <summary>
    /// Builds the query that reads one page of the sessions a training is offered in.
    /// </summary>
    /// <param name="pagination">The page the caller asked for.</param>
    /// <param name="trainingId">The training the route names.</param>
    /// <returns>The query.</returns>
    public static GetOfferedSessionsByTrainingIdQuery ToGetOfferedSessionsByTrainingIdQuery(
        this PaginationHttpRequest pagination,
        Guid trainingId) =>
        new() { TrainingId = trainingId, Paging = pagination.ToPageRequest() };

    /// <summary>
    /// Builds the query that reads what anybody may of the opinions about a training.
    /// </summary>
    /// <param name="pagination">The page of comments the caller asked for.</param>
    /// <param name="trainingId">The training the route names.</param>
    /// <returns>The query.</returns>
    public static GetReviewsByTrainingIdQuery ToGetReviewsByTrainingIdQuery(
        this PaginationHttpRequest pagination,
        Guid trainingId) =>
        new() { TrainingId = trainingId, Paging = pagination.ToPageRequest() };

    /// <summary>
    /// Builds the query that reads what anybody may of the opinions about a trainer.
    /// </summary>
    /// <param name="pagination">The page of comments the caller asked for.</param>
    /// <param name="trainerId">The trainer the route names.</param>
    /// <returns>The query.</returns>
    public static GetReviewsByTrainerIdQuery ToGetReviewsByTrainerIdQuery(
        this PaginationHttpRequest pagination,
        Guid trainerId) =>
        new() { TrainerId = trainerId, Paging = pagination.ToPageRequest() };

    /// <summary>
    /// Builds the query that reads one page of the caller's sessions of one of their trainings.
    /// </summary>
    /// <param name="pagination">The page the caller asked for.</param>
    /// <param name="trainingId">The training the route names.</param>
    /// <returns>The query.</returns>
    public static GetTrainingSessionsByTrainingIdQuery ToGetTrainingSessionsByTrainingIdQuery(
        this PaginationHttpRequest pagination,
        Guid trainingId) =>
        new() { TrainingId = trainingId, Paging = pagination.ToPageRequest() };

    /// <summary>
    /// Builds the command that opens the sheet of one day of one of the caller's sessions.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <returns>The command.</returns>
    public static OpenAttendanceSheetCommand ToOpenAttendanceSheetCommand(Guid trainingSessionId, Guid trainingOccurrenceId)
        => new() { TrainingSessionId = trainingSessionId, TrainingOccurrenceId = trainingOccurrenceId };

    /// <summary>
    /// Builds the command that takes the mark of one participant.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <returns>The command.</returns>
    public static RecordAttendanceMarkCommand ToCommand(
        this RecordAttendanceMarkHttpRequest request,
        Guid trainingSessionId,
        Guid trainingOccurrenceId,
        Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new RecordAttendanceMarkCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            EnrollmentId = enrollmentId,
            Mark = request.Mark
        };
    }

    /// <summary>
    /// Builds the command that closes the sheet of one day.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <returns>The command.</returns>
    public static CloseAttendanceSheetCommand ToCloseAttendanceSheetCommand(Guid trainingSessionId, Guid trainingOccurrenceId)
        => new() { TrainingSessionId = trainingSessionId, TrainingOccurrenceId = trainingOccurrenceId };

    /// <summary>
    /// Builds the command that declares a day not given.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <returns>The command.</returns>
    public static DeclareOccurrenceNotGivenCommand ToCommand(
        this DeclareDayNotGivenHttpRequest request,
        Guid trainingSessionId,
        Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new DeclareOccurrenceNotGivenCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            Cause = request.Cause,
            Note = request.Note
        };
    }

    /// <summary>
    /// Builds the query that reads the sheet of one day of one of the caller's sessions.
    /// </summary>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="trainingOccurrenceId">The occurrence the route names.</param>
    /// <returns>The query.</returns>
    public static GetAttendanceSheetByTrainingOccurrenceIdQuery ToGetAttendanceSheetByTrainingOccurrenceIdQuery(
        Guid trainingSessionId,
        Guid trainingOccurrenceId)
        => new() { TrainingSessionId = trainingSessionId, TrainingOccurrenceId = trainingOccurrenceId };

    /// <summary>Read a session's evaluation register.</summary>
    public static GetEvaluationsByTrainingSessionIdQuery ToGetEvaluationsByTrainingSessionIdQuery(Guid trainingSessionId)
        => new() { TrainingSessionId = trainingSessionId };

    /// <summary>Write a complete assessment.</summary>
    public static EvaluateParticipantCommand ToCommand(this EvaluateParticipantHttpRequest request,
        Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new EvaluateParticipantCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            EnrollmentId = enrollmentId,
            Score = request.Score,
            Comment = request.Comment,
            Motives = request.Motives
        };
    }

    /// <summary>Address the observation to the entry named in the route.</summary>
    public static RecordAttendanceObservationCommand ToCommand(this RecordAttendanceObservationHttpRequest request,
        Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new RecordAttendanceObservationCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            EnrollmentId = enrollmentId,
            Text = request.Text
        };
    }

    /// <summary>Find enrolled people by both names.</summary>
    public static SearchAttendanceParticipantsQuery ToAttendanceParticipantsQuery(
        string firstname, string lastname, PaginationHttpRequest? pagination) =>
        new() { Firstname = firstname, Lastname = lastname, Paging = pagination.ToPageRequest() };

    /// <summary>Request the selected person's recorded marks.</summary>
    public static GetAttendanceMarksByParticipantIdQuery ToParticipantMarksQuery(Guid participantId, PaginationHttpRequest? pagination) =>
        new() { ParticipantId = participantId, Paging = pagination.ToPageRequest() };

    /// <summary>Find enrolled people by both names.</summary>
    public static SearchEnrolledParticipantsQuery ToEnrolledParticipantsQuery(
        string firstname, string lastname, PaginationHttpRequest? pagination) =>
        new() { Firstname = firstname, Lastname = lastname, Paging = pagination.ToPageRequest() };

    /// <summary>Request the administrator's decision view.</summary>
    public static GetDisciplineCasesByParticipantIdQuery ToDisciplineCasesQuery(Guid participantId, PaginationHttpRequest? pagination) =>
        new() { ParticipantId = participantId, Paging = pagination.ToPageRequest() };

    /// <summary>Request the selected person's history.</summary>
    public static GetParticipantHistoryByParticipantIdQuery ToParticipantHistoryQuery(Guid participantId, PaginationHttpRequest? pagination) =>
        new() { ParticipantId = participantId, Paging = pagination.ToPageRequest() };

    /// <summary>Take the correction target from the route.</summary>
    public static CorrectAttendanceMarkCommand ToCommand(this CorrectAttendanceMarkHttpRequest request,
        Guid trainingOccurrenceId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CorrectAttendanceMarkCommand
        {
            TrainingOccurrenceId = trainingOccurrenceId,
            EnrollmentId = enrollmentId,
            ExpectedMark = request.ExpectedMark,
            Mark = request.Mark,
            Reason = request.Reason
        };
    }

    /// <summary>Ordinary offers are onsite. A late approval determines its own seat.</summary>
    public static EnrollInTrainingSessionCommand ToAcceptSeatOfferCommand(Guid trainingSessionId, Guid waitingEntryId,
        string? travelAcknowledgment = null, string? offerRevision = null, string? prerequisitesReference = null)
        => new()
        {
            TrainingSessionId = trainingSessionId,
            WaitingEntryId = waitingEntryId,
            Seat = "Onsite",
            ReviewedOffer = offerRevision,
            TravelAcknowledgment = travelAcknowledgment,
            PrerequisitesReference = prerequisitesReference
        };

    /// <summary>Reads what the caller confirms before taking a seat in the session.</summary>
    public static GetPrerequisitesByTrainingSessionIdQuery ToGetPrerequisitesByTrainingSessionIdQuery(Guid trainingSessionId)
        => new() { TrainingSessionId = trainingSessionId };

    /// <summary>Requests a whole-session onsite place.</summary>
    public static JoinWaitingListCommand ToJoinWaitingListCommand(Guid trainingSessionId)
        => new() { TrainingSessionId = trainingSessionId };

    /// <summary>Removes the caller’s request, declining any offer.</summary>
    public static LeaveWaitingListCommand ToLeaveWaitingListCommand(Guid trainingSessionId, Guid waitingEntryId)
        => new() { TrainingSessionId = trainingSessionId, WaitingEntryId = waitingEntryId };

    /// <summary>Gets the caller’s active request and deadline.</summary>
    public static GetWaitingEntryByTrainingSessionIdQuery ToGetWaitingEntryByTrainingSessionIdQuery(Guid trainingSessionId)
        => new() { TrainingSessionId = trainingSessionId };

    /// <summary>Gets the seat held for the caller in a session of the training, or their oldest valid request.</summary>
    public static GetWaitingPriorityByTrainingIdQuery ToGetWaitingPriorityByTrainingIdQuery(Guid trainingId)
        => new() { TrainingId = trainingId };

    /// <summary>Declare how many minutes of an interrupted occurrence were taught.</summary>
    public static DeclareTaughtMinutesCommand ToCommand(this DeclareTaughtMinutesHttpRequest request, Guid trainingSessionId, Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new DeclareTaughtMinutesCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            Minutes = request.Minutes
        };
    }

    /// <summary>Correct the teaching time for a disputed occurrence.</summary>
    public static CorrectTaughtMinutesCommand ToCommand(this CorrectTaughtMinutesHttpRequest request, Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CorrectTaughtMinutesCommand
        {
            TrainingOccurrenceId = trainingOccurrenceId,
            Minutes = request.Minutes,
            ExpectedMinutes = request.ExpectedMinutes,
            Reason = request.Reason
        };
    }

    /// <summary>Look up reviewable teaching time by Brussels day.</summary>
    public static GetTeachingTimesByDayQuery ToTeachingTimesQuery(DateOnly day, PaginationHttpRequest? pagination) =>
        new() { Day = day, Paging = pagination.ToPageRequest() };

    /// <summary>Carry the class to move. Only the center endpoint supplies administrative scope.</summary>
    public static ChangeOccurrenceVenueCommand ToCommand(this ChangeOccurrenceVenueHttpRequest request, bool administration)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ChangeOccurrenceVenueCommand(
            new ChangeOccurrenceVenueRequest(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart,
                request.Place.ToParts(), request.OnsiteCapacity, request.Reason),
            administration);
    }

    /// <summary>Carry the class to call off. Only the center endpoint supplies administrative scope.</summary>
    public static CancelOccurrenceCommand ToCommand(this CancelOccurrenceHttpRequest request, bool administration)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CancelOccurrenceCommand(
            new CancelOccurrenceRequest(
                request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart, request.Cause, request.Note),
            administration);
    }

    /// <summary>Only the policy-protected center endpoint can supply administrative scope.</summary>
    public static PostponeOccurrenceCommand ToCommand(this PostponeOccurrenceHttpRequest request, bool administration)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new PostponeOccurrenceCommand(
            new PostponeOccurrenceRequest(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart), administration);
    }

    /// <summary>Only the policy-protected center endpoint can take an absence back for its trainer.</summary>
    public static TakeBackAbsenceCommand ToTakeBackCommand(this OwnClassHttpRequest request, bool administration)
        => new(request.ToApplicationRequest(), administration);

    /// <summary>The session's trainer asks for themselves.</summary>
    public static RequestClassReturnCommand ToReturnCommand(this OwnClassHttpRequest request)
        => new(request.ToApplicationRequest());

    /// <summary>The colleague gives up their own class.</summary>
    public static GiveUpClassCommand ToGiveUpCommand(this OwnClassHttpRequest request)
        => new(request.ToApplicationRequest());

    /// <summary>Name the class and the time the organizer was shown.</summary>
    public static OwnClassRequest ToApplicationRequest(this OwnClassHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new OwnClassRequest(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart);
    }

    /// <summary>Read the selected sessions and optional alternative date.</summary>
    public static ReplacementProposalRequest ToApplicationRequest(this ReplacementProposalHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ReplacementProposalRequest(request.TrainingSessionId, request.CandidateId, request.OccurrenceIds,
            request.Day, request.StartsAt, request.EndsAt, request.QualificationConfirmed);
    }

    /// <summary>Scope is fixed by the authorized endpoint.</summary>
    public static ProposeTrainerReplacementCommand ToCommand(this ReplacementProposalHttpRequest request, bool administration)
        => new(request.ToApplicationRequest(), administration);

    /// <summary>The invited colleague's explicit answer.</summary>
    public static AnswerTrainerReplacementCommand ToCommand(this ReplacementAnswerHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new AnswerTrainerReplacementCommand(request.TrainingSessionId, request.InvitationId, request.Accept.GetValueOrDefault());
    }

    /// <summary>Scope is fixed by the authorized endpoint.</summary>
    public static GetReplacementSessionsByScopeQuery ToReplacementQuery(this PaginationHttpRequest? paging, bool administration)
        => new(administration, paging.ToPageRequest());

    /// <summary>Only paging is supplied by the caller.</summary>
    public static GetPersonalCalendarByCurrentMemberQuery ToPersonalCalendarQuery(this PaginationHttpRequest pagination)
        => new(pagination.ToPageRequest());
    /// <summary>Report an absence on a single date.</summary>
    public static ReportAbsenceCommand ToCommand(this ReportAbsenceHttpRequest request, Guid enrollmentId, Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ReportAbsenceCommand
        {
            EnrollmentId = enrollmentId,
            TrainingOccurrenceId = trainingOccurrenceId,
            RequestJustification = request.RequestJustification
        };
    }

    /// <summary>Retract the declaration.</summary>
    public static RetractAbsenceCommand ToRetractAbsenceCommand(Guid enrollmentId, Guid trainingOccurrenceId)
        => new() { EnrollmentId = enrollmentId, TrainingOccurrenceId = trainingOccurrenceId };

    /// <summary>Identify the reports visible to the assigned trainer.</summary>
    public static GetAbsenceReportsByOccurrenceQuery ToAbsenceReportsQuery(
        Guid trainingSessionId, Guid trainingOccurrenceId, PaginationHttpRequest? pagination)
        => new() { TrainingSessionId = trainingSessionId, TrainingOccurrenceId = trainingOccurrenceId, Paging = pagination.ToPageRequest() };

    /// <summary>Read one page of pending administrative decisions.</summary>
    public static GetPendingAbsencesByCurrentAdministratorQuery ToPendingAbsencesQuery(PaginationHttpRequest? pagination)
        => new() { Paging = pagination.ToPageRequest() };

    /// <summary>Review the exact declaration the administrator saw.</summary>
    public static ReviewAbsenceCommand ToCommand(this ReviewAbsenceHttpRequest request, Guid trainingSessionId,
        Guid trainingOccurrenceId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ReviewAbsenceCommand
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            EnrollmentId = enrollmentId,
            ReportedAt = request.ReportedAt,
            Accepted = request.Accepted
        };
    }

    /// <summary>Read pending attendance requests.</summary>
    public static GetPendingReviewsByCurrentAdministratorQuery ToPendingReviewsQuery(PaginationHttpRequest? pagination)
        => new() { Paging = pagination.ToPageRequest() };

    /// <summary>Decide a pending challenge.</summary>
    public static DecideAttendanceReviewCommand ToCommand(this DecideAttendanceReviewHttpRequest request,
        Guid enrollmentId, Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new DecideAttendanceReviewCommand
        {
            EnrollmentId = enrollmentId,
            TrainingOccurrenceId = trainingOccurrenceId,
            RequestedAt = request.RequestedAt,
            Appeal = request.Appeal,
            ExpectedMark = request.ExpectedMark,
            ExpectedMarkRevision = request.ExpectedMarkRevision,
            Accepted = request.Accepted,
            Reason = request.Reason
        };
    }

    /// <summary>Request review of a mark on the caller’s enrollment.</summary>
    public static RequestAttendanceReviewCommand ToCommand(this RequestAttendanceReviewHttpRequest request,
        Guid enrollmentId, Guid trainingOccurrenceId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new RequestAttendanceReviewCommand
        {
            EnrollmentId = enrollmentId,
            TrainingOccurrenceId = trainingOccurrenceId,
            RequestedMark = request.RequestedMark,
            Appeal = request.Appeal
        };
    }

    /// <summary>Address the attendance times to the reviewed entry.</summary>
    public static CorrectAttendanceTimeCommand ToCommand(this CorrectAttendanceTimeHttpRequest request,
        Guid trainingOccurrenceId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CorrectAttendanceTimeCommand
        {
            TrainingOccurrenceId = trainingOccurrenceId,
            EnrollmentId = enrollmentId,
            Time = request.ToTimeRequest()
        };
    }

    /// <summary>Address the observed times to one participant.</summary>
    public static RecordAttendanceTimeCommand ToCommand(this AttendanceTimeHttpRequest request,
        Guid trainingSessionId, Guid trainingOccurrenceId, Guid enrollmentId)
        => new()
        {
            TrainingSessionId = trainingSessionId,
            TrainingOccurrenceId = trainingOccurrenceId,
            EnrollmentId = enrollmentId,
            Time = request.ToTimeRequest()
        };

    /// <summary>Reconfirms the schedule the caller saw.</summary>
    public static ReconfirmEnrollmentCommand ToReconfirmEnrollmentCommand(Guid enrollmentId, Guid firstScheduleId) =>
        new(enrollmentId, firstScheduleId);

    /// <summary>Restates the break the participant asks for, on the dates they read.</summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <returns>The command.</returns>
    public static RequestParticipationBreakCommand ToRequestParticipationBreakCommand(
        this RequestParticipationBreakHttpRequest request, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new RequestParticipationBreakCommand(enrollmentId, new ParticipationBreakRequest(
            [.. request.Occurrences.Select(ToBreakOccurrenceRequest)], request.ReturnOccurrence.ToBreakOccurrenceRequest()));
    }

    private static BreakOccurrenceRequest ToBreakOccurrenceRequest(this BreakOccurrenceHttpRequest occurrence)
        => new(occurrence.TrainingOccurrenceId, occurrence.ExpectedStart);

    /// <summary>Builds the command that takes a request for a break back.</summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <returns>The command.</returns>
    public static RetractParticipationBreakCommand ToRetractParticipationBreakCommand(Guid enrollmentId)
        => new(enrollmentId);

    /// <summary>Builds the command that ends a break early.</summary>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <returns>The command.</returns>
    public static ReturnFromParticipationBreakCommand ToReturnFromParticipationBreakCommand(Guid enrollmentId)
        => new(enrollmentId);

    /// <summary>Builds the command that answers a request for a break.</summary>
    /// <param name="request">The contract the action bound.</param>
    /// <param name="trainingSessionId">The session the route names.</param>
    /// <param name="enrollmentId">The enrollment the route names.</param>
    /// <returns>The command.</returns>
    public static DecideParticipationBreakCommand ToDecideParticipationBreakCommand(
        this DecideParticipationBreakHttpRequest request, Guid trainingSessionId, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new DecideParticipationBreakCommand(trainingSessionId, enrollmentId, request.RequestedAt, request.Approved);
    }

    /// <summary>Build the command that shares the caller's practical needs.</summary>
    public static RequestAccommodationsCommand ToCommand(this RequestAccommodationsHttpRequest request, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new RequestAccommodationsCommand(enrollmentId, request.Needs, request.Consent);
    }

    /// <summary>Build the command that deletes them.</summary>
    public static DeleteAccommodationRequestCommand ToDeleteAccommodationRequestCommand(Guid enrollmentId) => new(enrollmentId);

    /// <summary>Scope is fixed by the authorized endpoint.</summary>
    public static GetAccommodationRequestsBySessionQuery ToAccommodationRequestsQuery(
        this PaginationHttpRequest? pagination, Guid trainingSessionId, bool administration)
        => new(trainingSessionId, administration, pagination.ToPageRequest());

    /// <summary>Send the caller's answer to the survey of their session.</summary>
    public static GiveFeedbackCommand ToCommand(this GiveFeedbackHttpRequest request, Guid enrollmentId)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new GiveFeedbackCommand
        {
            EnrollmentId = enrollmentId,
            Reviews = new FeedbackRequest(
                new SubjectReviewRequest(request.Trainer.Stars, request.Trainer.Comment),
                new SubjectReviewRequest(request.Training.Stars, request.Training.Comment))
        };
    }

    /// <summary>Read back the answer an enrollment of the caller gave.</summary>
    public static GetFeedbackAnswerByEnrollmentIdQuery ToGetFeedbackAnswerByEnrollmentIdQuery(Guid enrollmentId)
        => new(enrollmentId);

    /// <summary>Delete the answer an enrollment of the caller gave.</summary>
    public static DeleteFeedbackCommand ToDeleteFeedbackCommand(Guid enrollmentId) => new(enrollmentId);

    /// <summary>Read the caller's own right to answer surveys.</summary>
    public static GetFeedbackRightByCurrentMemberQuery ToGetFeedbackRightByCurrentMemberQuery() => new();

    /// <summary>Read the survey of one of the caller's sessions.</summary>
    public static GetFeedbackByTrainingSessionIdQuery ToGetFeedbackByTrainingSessionIdQuery(Guid trainingSessionId)
        => new(trainingSessionId);

    /// <summary>Read one page of the surveyed sessions.</summary>
    public static GetSurveyedSessionsQuery ToSurveyedSessionsQuery(PaginationHttpRequest? pagination)
        => new(pagination.ToPageRequest());

    /// <summary>Maps the request to make up a class, with the identifier the controller publishes.</summary>
    public static RequestMakeUpCommand ToCommand(this RequestMakeUpHttpRequest request)
        => new(Guid.NewGuid(), request.ToApplicationRequest());

    /// <summary>Maps the class a trainer designates.</summary>
    public static ProposeMakeUpCommand ToCommand(this MakeUpClassHttpRequest request, Guid makeUpId)
        => new(makeUpId, request.ToApplicationRequest());

    /// <summary>Maps what a participant confirms.</summary>
    public static ConfirmMakeUpCommand ToCommand(this ConfirmMakeUpHttpRequest request, Guid makeUpId)
        => new(makeUpId, request.ToApplicationRequest());

    /// <summary>Builds the refusal of a request to make up a class.</summary>
    public static RefuseMakeUpCommand ToRefuseMakeUpCommand(Guid makeUpId) => new(makeUpId);

    /// <summary>Builds the cancellation of a make-up.</summary>
    public static CancelMakeUpCommand ToCancelMakeUpCommand(Guid makeUpId) => new(makeUpId);

    /// <summary>Maps the page of classes a participant may wish for.</summary>
    public static GetMakeUpClassesByMissedOccurrenceQuery ToMakeUpClassesQuery(
        this PaginationHttpRequest pagination, Guid enrollmentId, Guid trainingOccurrenceId)
        => new(enrollmentId, trainingOccurrenceId, pagination.ToPageRequest());

    /// <summary>Maps the page of make-ups open for a trainer.</summary>
    public static GetMakeUpRequestsByCurrentTrainerQuery ToMakeUpRequestsQuery(this PaginationHttpRequest pagination)
        => new(pagination.ToPageRequest());

    /// <summary>Maps what closes rooms, with the identifier the controller publishes.</summary>
    public static DeclareRoomClosureCommand ToCommand(this DeclareRoomClosureHttpRequest request)
        => new(Guid.NewGuid(), request.ToApplicationRequest());

    /// <summary>Builds the lifting of a room closure.</summary>
    public static LiftRoomClosureCommand ToLiftRoomClosureCommand(Guid roomClosureId) => new(roomClosureId);

    /// <summary>Maps the page of room closures.</summary>
    public static GetRoomClosuresQuery ToRoomClosuresQuery(PaginationHttpRequest? pagination) => new(pagination.ToPageRequest());

    /// <summary>Builds the reading of one room closure.</summary>
    public static GetRoomClosureByIdQuery ToRoomClosureByIdQuery(Guid roomClosureId) => new(roomClosureId);

    /// <summary>Maps the report of a comment.</summary>
    public static ReportCommentCommand ToCommand(this ReportCommentHttpRequest request, Guid commentId)
        => new(commentId, request.Ground);

    /// <summary>Maps a decision about a reported comment.</summary>
    public static DecideCommentReportCommand ToCommand(
        this DecideCommentReportHttpRequest request, Guid commentReportId, byte[] expectedVersion)
        => new(commentReportId, request.Decision, expectedVersion);

    /// <summary>Maps a search for the author of a removed comment, with the identifier the controller publishes.</summary>
    public static SearchCommentAuthorCommand ToCommand(this SearchCommentAuthorHttpRequest request, Guid commentReportId)
        => new(Guid.NewGuid(), commentReportId, request.Reason);

    /// <summary>Maps the page of reported comments.</summary>
    public static GetCommentReportsByStatusQuery ToQuery(
        this CommentReportFilterHttpRequest? filter, PaginationHttpRequest? pagination)
        => new(filter?.Status, pagination.ToPageRequest());

    /// <summary>Builds the reading of one report.</summary>
    public static GetCommentReportByIdQuery ToCommentReportByIdQuery(Guid commentReportId) => new(commentReportId);

    /// <summary>Builds the reading of what a search found.</summary>
    public static GetFoundAuthorBySearchQuery ToFoundAuthorQuery(Guid commentReportId, Guid authorSearchId)
        => new(commentReportId, authorSearchId);
}
