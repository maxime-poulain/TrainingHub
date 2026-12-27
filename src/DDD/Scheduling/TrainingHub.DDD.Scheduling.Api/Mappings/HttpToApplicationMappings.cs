using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.DDD.Scheduling.Application.Services.TrainerCalendarServices;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainerCalendars;
using TrainingHub.Shared.Scheduling.Api.Contracts.Attendance;
using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.DDD.Scheduling.Api.Mappings;

/// <summary>
/// Turns Scheduling's request contracts into the messages this stack's application services accept.
/// </summary>
/// <remarks>
/// It lives in the API project because it is the only place that knows both sides. The contracts
/// are shared with the CQRS stack; what they are translated into is not, which is exactly why the
/// translation is per stack while the contract is not.
/// </remarks>
public static class HttpToApplicationMappings
{
    /// <summary>Map the private invitation the session owner authorized.</summary>
    public static LateInvitationRequest ToApplicationRequest(this LateInvitationHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new LateInvitationRequest(request.MemberId, request.Remote);
    }

    /// <summary>Passes the four local components of an interval to the calendar service.</summary>
    public static UnavailabilityRequest ToApplicationRequest(this UnavailabilityHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new UnavailabilityRequest(
            request.StartDay.GetValueOrDefault(), request.StartsAt.GetValueOrDefault(),
            request.EndDay.GetValueOrDefault(), request.EndsAt.GetValueOrDefault());
    }

    /// <summary>
    /// Builds the creation request for <c>ITrainingSessionApplicationService.CreateAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingSessionCreationRequest ToApplicationRequest(this CreateTrainingSessionHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainingSessionCreationRequest { TrainingId = request.TrainingId };
    }

    /// <summary>
    /// Builds the planning request for <c>ITrainingSessionApplicationService.PlanOccurrenceAsync</c>.
    /// The session is passed alongside, not inside: it comes from the route, not from the body.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingOccurrencePlanningRequest ToApplicationRequest(this PlanTrainingOccurrenceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The contract declares the three required, so model validation has already refused a
        // request that left one out: the defaults below are never what a caller meant.
        return new TrainingOccurrencePlanningRequest
        {
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault()
        };
    }

    /// <summary>
    /// Builds the delivery request for <c>ITrainingSessionApplicationService.ChangeDeliveryAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingSessionDeliveryRequest ToApplicationRequest(this ChangeTrainingSessionDeliveryHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainingSessionDeliveryRequest
        {
            Mode = request.Mode,
            Place = request.Place?.ToParts(),
            OnsiteCapacity = request.OnsiteCapacity,
            RemoteRoom = request.RemoteRoom?.ToParts()
        };
    }

    /// <summary>
    /// Builds the enrollment-period request for
    /// <c>ITrainingSessionApplicationService.ChangeEnrollmentPeriodAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingSessionEnrollmentPeriodRequest ToApplicationRequest(
        this ChangeTrainingSessionEnrollmentPeriodHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Required by the contract, so model validation has already refused a missing one.
        return new TrainingSessionEnrollmentPeriodRequest
        {
            OpensOn = request.OpensOn.GetValueOrDefault(),
            OpensAt = request.OpensAt.GetValueOrDefault(),
            ClosesOn = request.ClosesOn.GetValueOrDefault(),
            ClosesAt = request.ClosesAt.GetValueOrDefault()
        };
    }

    /// <summary>
    /// Builds the cancellation request for <c>ITrainingSessionApplicationService.CancelAsync</c>.
    /// The session is passed alongside: it comes from the route, not from the body.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingSessionCancellationRequest ToApplicationRequest(this CancelTrainingSessionHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainingSessionCancellationRequest { Cause = request.Cause, Note = request.Note };
    }

    /// <summary>
    /// Builds the request for <c>ITrainingSessionApplicationService.ChangeOccurrenceScheduleAsync</c>:
    /// a new day and hours, read like a planning.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingOccurrencePlanningRequest ToApplicationRequest(this ChangeTrainingOccurrenceScheduleHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Required by the contract, so model validation has already refused a missing one.
        return new TrainingOccurrencePlanningRequest
        {
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault()
        };
    }

    /// <summary>
    /// Builds the request for <c>ITrainingSessionApplicationService.RescheduleOccurrenceAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingOccurrenceRescheduleRequest ToApplicationRequest(this RescheduleTrainingOccurrenceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new TrainingOccurrenceRescheduleRequest
        {
            Day = request.Day.GetValueOrDefault(),
            StartsAt = request.StartsAt.GetValueOrDefault(),
            EndsAt = request.EndsAt.GetValueOrDefault(),
            Reason = request.Reason,
            Note = request.Note
        };
    }

    /// <summary>
    /// Builds the price request for <c>ITrainingSessionApplicationService.ChangePriceAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static TrainingSessionPriceRequest ToApplicationRequest(this ChangeTrainingSessionPriceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Required by the contract, so model validation has already refused a missing one.
        return new TrainingSessionPriceRequest
        {
            AmountExcludingVat = request.AmountExcludingVat.GetValueOrDefault(),
            VatRate = request.VatRate.GetValueOrDefault()
        };
    }
    /// <summary>
    /// Builds the enrollment request for <c>IEnrollmentApplicationService.EnrollAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static EnrollmentRequest ToApplicationRequest(this EnrollInTrainingSessionHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new EnrollmentRequest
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
    /// Builds the seat request for <c>IEnrollmentApplicationService.ChangeSeatAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static EnrollmentSeatRequest ToApplicationRequest(this ChangeEnrollmentSeatHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new EnrollmentSeatRequest { Seat = request.Seat, TravelAcknowledgment = request.TravelAcknowledgment };
    }

    /// <summary>
    /// Builds the mark request for <c>IAttendanceApplicationService.RecordMarkAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static AttendanceMarkRequest ToApplicationRequest(this RecordAttendanceMarkHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new AttendanceMarkRequest { Mark = request.Mark };
    }

    /// <summary>
    /// Builds the request for <c>IAttendanceApplicationService.DeclareOccurrenceNotGivenAsync</c>.
    /// </summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static OccurrenceNotGivenRequest ToApplicationRequest(this DeclareDayNotGivenHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new OccurrenceNotGivenRequest { Cause = request.Cause, Note = request.Note };
    }

    /// <summary>Translate the trainer's revision.</summary>
    public static EvaluationRequest ToApplicationRequest(this EvaluateParticipantHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new EvaluationRequest { Score = request.Score, Comment = request.Comment, Motives = request.Motives };
    }

    /// <summary>Pass the confidential observation to the attendance service.</summary>
    public static AttendanceObservationRequest ToApplicationRequest(this RecordAttendanceObservationHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new AttendanceObservationRequest { Text = request.Text };
    }

    /// <summary>Pass the expected mark and the proposed correction to Scheduling.</summary>
    public static AttendanceCorrectionRequest ToApplicationRequest(this CorrectAttendanceMarkHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new AttendanceCorrectionRequest
        {
            ExpectedMark = request.ExpectedMark,
            Mark = request.Mark,
            Reason = request.Reason
        };
    }

    /// <summary>Declare how many minutes of an interrupted occurrence were taught.</summary>
    public static DeclareTaughtMinutesRequest ToApplicationRequest(this DeclareTaughtMinutesHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new DeclareTaughtMinutesRequest
        {
            Minutes = request.Minutes
        };
    }

    /// <summary>Correct the teaching time for a disputed occurrence.</summary>
    public static CorrectTaughtMinutesRequest ToApplicationRequest(this CorrectTaughtMinutesHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CorrectTaughtMinutesRequest
        {
            Minutes = request.Minutes,
            ExpectedMinutes = request.ExpectedMinutes,
            Reason = request.Reason
        };
    }

    /// <summary>Carry the class to move, with the start the organizer confirmed, its new place and their reason.</summary>
    public static ChangeOccurrenceVenueRequest ToApplicationRequest(this ChangeOccurrenceVenueHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ChangeOccurrenceVenueRequest(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart,
            request.Place.ToParts(), request.OnsiteCapacity, request.Reason);
    }

    /// <summary>Carry the class to call off, with the start the organizer confirmed and their reason.</summary>
    public static CancelOccurrenceRequest ToApplicationRequest(this CancelOccurrenceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CancelOccurrenceRequest(
            request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart, request.Cause, request.Note);
    }

    /// <summary>Carry the confirmed appointment through to Scheduling.</summary>
    public static PostponeOccurrenceRequest ToApplicationRequest(this PostponeOccurrenceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new PostponeOccurrenceRequest(request.TrainingSessionId, request.OccurrenceId, request.ExpectedStart);
    }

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

    /// <summary>Translate the declaration.</summary>
    public static ReportAbsenceRequest ToApplicationRequest(this ReportAbsenceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ReportAbsenceRequest(request.RequestJustification);
    }

    /// <summary>Translate a decision for a specific report.</summary>
    public static ReviewAbsenceRequest ToApplicationRequest(this ReviewAbsenceHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new ReviewAbsenceRequest(request.Accepted, request.ReportedAt);
    }

    /// <summary>Decide a pending challenge.</summary>
    public static AttendanceDecisionRequest ToApplicationRequest(this DecideAttendanceReviewHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new AttendanceDecisionRequest(request.RequestedAt, request.Appeal, request.ExpectedMark,
            request.ExpectedMarkRevision, request.Accepted, request.Reason);
    }

    /// <summary>Request review of a mark on the caller’s enrollment.</summary>
    public static AttendanceReviewRequest ToApplicationRequest(this RequestAttendanceReviewHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new AttendanceReviewRequest(request.RequestedMark, request.Appeal);
    }

    /// <summary>Map the reviewed attendance evidence.</summary>
    public static CorrectAttendanceTimeRequest ToApplicationRequest(this CorrectAttendanceTimeHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return request.ToTimeRequest();
    }

    /// <summary>Map the observed times.</summary>
    public static AttendanceTimeRequest ToApplicationRequest(this AttendanceTimeHttpRequest request)
        => request.ToTimeRequest();

    /// <summary>Restates the break the participant asks for, on the dates they read.</summary>
    /// <param name="request">The contract the action bound.</param>
    /// <returns>The application request.</returns>
    public static ParticipationBreakRequest ToParticipationBreakRequest(this RequestParticipationBreakHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return new ParticipationBreakRequest(
            [.. request.Occurrences.Select(ToBreakOccurrenceRequest)], request.ReturnOccurrence.ToBreakOccurrenceRequest());
    }

    private static BreakOccurrenceRequest ToBreakOccurrenceRequest(this BreakOccurrenceHttpRequest occurrence)
        => new(occurrence.TrainingOccurrenceId, occurrence.ExpectedStart);

    /// <summary>Build the needs a participant shares.</summary>
    public static AccommodationsRequest ToApplicationRequest(this RequestAccommodationsHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new AccommodationsRequest { Needs = request.Needs, Consent = request.Consent };
    }

    /// <summary>Send the caller's answer to the survey of their session.</summary>
    public static FeedbackRequest ToApplicationRequest(this GiveFeedbackHttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new FeedbackRequest(
            new SubjectReviewRequest(request.Trainer.Stars, request.Trainer.Comment),
            new SubjectReviewRequest(request.Training.Stars, request.Training.Comment));
    }
}
