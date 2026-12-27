using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

/// <summary>
/// Everything that can go wrong with an enrollment, named by the aggregate that owns the rule
/// (ADR 0015). What the session refuses — no seat left, enrollment closed — keeps the session's
/// own codes.
/// </summary>
public static class EnrollmentErrorCodes
{
    /// <summary>A practical need was named that is not one of those offered.</summary>
    public static readonly ErrorCode UnknownAccommodationNeed = new("Enrollment.UnknownAccommodationNeed");

    /// <summary>An accommodation request names nothing to arrange.</summary>
    public static readonly ErrorCode NoAccommodationNeed = new("Enrollment.NoAccommodationNeed");

    /// <summary>The participant did not agree to share their practical needs.</summary>
    public static readonly ErrorCode AccommodationConsentRequired = new("Enrollment.AccommodationConsentRequired");

    /// <summary>No class is left for which anything could be arranged.</summary>
    public static readonly ErrorCode NothingToAccommodate = new("Enrollment.NothingToAccommodate");

    /// <summary>The declaration or justification can no longer be changed.</summary>
    public static readonly ErrorCode InvalidAbsence = new("Enrollment.InvalidAbsence");

    /// <summary>The participant needs to review the current offer.</summary>
    public static readonly ErrorCode OfferChanged = new("Enrollment.OfferChanged");

    /// <summary>The training states prerequisites and the member confirmed none.</summary>
    public static readonly ErrorCode PrerequisitesNotConfirmed = new("Enrollment.PrerequisitesNotConfirmed");

    /// <summary>The member confirmed a text that is no longer the one the training states.</summary>
    public static readonly ErrorCode PrerequisitesChanged = new("Enrollment.PrerequisitesChanged");

    /// <summary>The prerequisites are blank, or longer than a declaration keeps.</summary>
    public static readonly ErrorCode InvalidPrerequisites = new("Enrollment.InvalidPrerequisites");

    /// <summary>The two sessions cannot be exchanged on the agreed terms.</summary>
    public static readonly ErrorCode InvalidTransfer = new("Enrollment.InvalidTransfer");

    /// <summary>The document history is missing or out of sequence.</summary>
    public static readonly ErrorCode InvalidDocument = new("Enrollment.InvalidDocument");

    /// <summary>The requested reprimand cannot be corrected.</summary>
    public static readonly ErrorCode InvalidReprimand = new("Enrollment.InvalidReprimand");

    /// <summary>Only a minor or a serious reprimand can be recorded.</summary>
    public static readonly ErrorCode InvalidReprimandSeverity = new("Enrollment.InvalidReprimandSeverity");

    /// <summary>The disciplinary record does not yet support exclusion.</summary>
    public static readonly ErrorCode ReprimandsRequired = new("Enrollment.ReprimandsRequired");

    /// <summary>Departure and discipline require the first start.</summary>
    public static readonly ErrorCode SessionNotStarted = new("Enrollment.SessionNotStarted");

    /// <summary>Teaching ended before the participant requested departure.</summary>
    public static readonly ErrorCode SessionOver = new("Enrollment.SessionOver");

    /// <summary>The actor cannot make this decision for this enrollment.</summary>
    public static readonly ErrorCode NotAuthorized = new("Enrollment.NotAuthorized");

    /// <summary>There is no exclusion to correct.</summary>
    public static readonly ErrorCode NotExcluded = new("Enrollment.NotExcluded");

    /// <summary>The member already holds a seat in this session.</summary>
    public static readonly ErrorCode AlreadyEnrolled = new("Enrollment.AlreadyEnrolled");

    /// <summary>The session trainer has already refused this participant.</summary>
    public static readonly ErrorCode RefusedByTheTrainer = new("Enrollment.RefusedByTheTrainer");

    /// <summary>The trainer must choose a recognized conduct motive.</summary>
    public static readonly ErrorCode InvalidMotive = new("Enrollment.InvalidMotive");

    /// <summary>A required justification is missing or invalid.</summary>
    public static readonly ErrorCode InvalidExplanation = new("Enrollment.InvalidExplanation");

    /// <summary>The trainer of the session asked to enroll in it.</summary>
    public static readonly ErrorCode OwnSession = new("Enrollment.OwnSession");

    /// <summary>The member has not proved the address every notice about the enrollment goes to.</summary>
    public static readonly ErrorCode UnverifiedParticipant = new("Enrollment.UnverifiedParticipant");

    /// <summary>The enrollment no longer holds a seat, so there is nothing to give back.</summary>
    public static readonly ErrorCode NotActive = new("Enrollment.NotActive");

    /// <summary>The refund the participant was told of is no longer due, so they decide again.</summary>
    public static readonly ErrorCode RefundNoLongerDue = new("Enrollment.RefundNoLongerDue");

    /// <summary>The session's first occurrence has begun, and the seat can no longer be given back.</summary>
    public static readonly ErrorCode SessionStarted = new("Enrollment.SessionStarted");

    /// <summary>An enrollment was asked to end with its session, and the session was not canceled.</summary>
    public static readonly ErrorCode SessionNotCanceled = new("Enrollment.SessionNotCanceled");

    /// <summary>A change of seat was built that takes the participant to the seat they already hold.</summary>
    public static readonly ErrorCode SeatUnchanged = new("Enrollment.SeatUnchanged");

    /// <summary>The participant already declined this occurrence and no longer holds a seat for it.</summary>
    public static readonly ErrorCode OccurrenceDeclined = new("Enrollment.OccurrenceDeclined");

    /// <summary>The start the participant answered is no longer the occurrence's.</summary>
    public static readonly ErrorCode ProposalChanged = new("Enrollment.ProposalChanged");

    /// <summary>The occurrence is held when the participant agreed to, or began before it moved.</summary>
    public static readonly ErrorCode NothingToDecline = new("Enrollment.NothingToDecline");

    /// <summary>The occurrence has started and can no longer be declined.</summary>
    public static readonly ErrorCode DeclineTooLate = new("Enrollment.DeclineTooLate");

    /// <summary>The break names no occurrence, no later return, the first occurrence, or skips one.</summary>
    public static readonly ErrorCode InvalidBreak = new("Enrollment.InvalidBreak");

    /// <summary>Another break is requested or still being taken.</summary>
    public static readonly ErrorCode BreakAlreadyOpen = new("Enrollment.BreakAlreadyOpen");

    /// <summary>The break, or a date it names, is no longer the one that was read.</summary>
    public static readonly ErrorCode BreakChanged = new("Enrollment.BreakChanged");

    /// <summary>The participant is on break for this occurrence.</summary>
    public static readonly ErrorCode OnBreak = new("Enrollment.OnBreak");

    /// <summary>The title an enrollment was asked to keep is blank or longer than a title may be.</summary>
    public static readonly ErrorCode InvalidAgreedTitle = new("Enrollment.InvalidAgreedTitle");

    /// <summary>No current schedule can receive this reply.</summary>
    public static readonly ErrorCode ReconfirmationUnavailable = new("Enrollment.ReconfirmationUnavailable");

    /// <summary>The session or the enrollment changed while the participant was reconfirming.</summary>
    public static readonly ErrorCode ReconfirmationOutdated = new("Enrollment.ReconfirmationOutdated");
}
