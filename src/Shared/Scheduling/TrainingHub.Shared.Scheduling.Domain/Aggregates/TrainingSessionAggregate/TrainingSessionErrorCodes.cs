using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Everything that can go wrong with a training session, named by the aggregate that owns the rule.
/// </summary>
/// <remarks>
/// The value objects of the aggregate raise their refusals from here too: each aggregate owns the
/// error codes it raises, prefixed with its own name (ADR 0015).
/// </remarks>
public static class TrainingSessionErrorCodes
{
    /// <summary>The supplied room code is malformed.</summary>
    public static readonly ErrorCode InvalidRoomCode = new("TrainingSession.InvalidRoomCode");

    /// <summary>Another session has already reserved this room.</summary>
    public static readonly ErrorCode RoomUnavailable = new("TrainingSession.RoomUnavailable");

    /// <summary>The member has already agreed to attend or teach at this time.</summary>
    public static readonly ErrorCode CommitmentConflict = new("TrainingSession.CommitmentConflict");

    /// <summary>The member needs to confirm a short trip between two physical venues.</summary>
    public static readonly ErrorCode TravelWarning = new("TrainingSession.TravelWarning");

    /// <summary>The room has space for a direct enrollment.</summary>
    public static readonly ErrorCode RoomAvailable = new("TrainingSession.RoomAvailable");

    /// <summary>The invitation is past its exclusive deadline.</summary>
    public static readonly ErrorCode OfferExpired = new("TrainingSession.OfferExpired");

    /// <summary>An occurrence ends before it starts, or at the instant it starts.</summary>
    public static readonly ErrorCode OccurrenceEndsBeforeItStarts = new("TrainingSession.OccurrenceEndsBeforeItStarts");

    /// <summary>A local time given for an occurrence or an enrollment period does not exist on that day in Brussels.</summary>
    public static readonly ErrorCode LocalTimeDoesNotExist = new("TrainingSession.LocalTimeDoesNotExist");

    /// <summary>A local time given for an occurrence or an enrollment period happens twice on that day in Brussels.</summary>
    public static readonly ErrorCode LocalTimeIsAmbiguous = new("TrainingSession.LocalTimeIsAmbiguous");

    /// <summary>The occurrence would continue past the following Brussels midnight.</summary>
    public static readonly ErrorCode OccurrenceEndsAfterMidnight = new("TrainingSession.OccurrenceEndsAfterMidnight");

    /// <summary>A Sunday or a statutory holiday cannot start an occurrence.</summary>
    public static readonly ErrorCode OccurrenceDayUnavailable = new("TrainingSession.OccurrenceDayUnavailable");

    /// <summary>The chosen pattern or count cannot produce the requested dates.</summary>
    public static readonly ErrorCode InvalidRepetition = new("TrainingSession.InvalidRepetition");

    /// <summary>An occurrence would start in the past.</summary>
    public static readonly ErrorCode OccurrenceInThePast = new("TrainingSession.OccurrenceInThePast");

    /// <summary>Two occurrences of the same session would overlap.</summary>
    public static readonly ErrorCode OccurrencesOverlap = new("TrainingSession.OccurrencesOverlap");

    /// <summary>The session already holds an occurrence under that identifier.</summary>
    public static readonly ErrorCode DuplicateOccurrence = new("TrainingSession.DuplicateOccurrence");

    /// <summary>The session holds no occurrence under that identifier.</summary>
    public static readonly ErrorCode UnknownOccurrence = new("TrainingSession.UnknownOccurrence");

    /// <summary>The session has no occurrence, and a published session needs at least one.</summary>
    public static readonly ErrorCode NoOccurrence = new("TrainingSession.NoOccurrence");

    /// <summary>The session does not say how it is delivered.</summary>
    public static readonly ErrorCode NoDelivery = new("TrainingSession.NoDelivery");

    /// <summary>The session does not say when enrollment opens and closes.</summary>
    public static readonly ErrorCode NoEnrollmentPeriod = new("TrainingSession.NoEnrollmentPeriod");

    /// <summary>The session does not say how many participants it needs to be held.</summary>
    public static readonly ErrorCode NoMinimumParticipants = new("TrainingSession.NoMinimumParticipants");

    /// <summary>Enrollment would close before it opens, or at the instant it opens.</summary>
    public static readonly ErrorCode EnrollmentClosesBeforeItOpens = new("TrainingSession.EnrollmentClosesBeforeItOpens");

    /// <summary>Enrollment would still be open when the first occurrence starts.</summary>
    public static readonly ErrorCode EnrollmentClosesAfterFirstOccurrence = new("TrainingSession.EnrollmentClosesAfterFirstOccurrence");

    /// <summary>A published session would offer an enrollment that has already closed.</summary>
    public static readonly ErrorCode EnrollmentAlreadyClosed = new("TrainingSession.EnrollmentAlreadyClosed");

    /// <summary>A price is below zero, above the ceiling, or finer than the cent.</summary>
    public static readonly ErrorCode InvalidPrice = new("TrainingSession.InvalidPrice");

    /// <summary>A price carries a VAT rate that is not one of the Belgian rates.</summary>
    public static readonly ErrorCode UnknownVatRate = new("TrainingSession.UnknownVatRate");

    /// <summary>A session is published without a price.</summary>
    public static readonly ErrorCode NoPrice = new("TrainingSession.NoPrice");

    /// <summary>Somebody has enrolled, so the price no longer changes.</summary>
    public static readonly ErrorCode PriceFrozen = new("TrainingSession.PriceFrozen");

    /// <summary>A trainer named a cancellation cause that is unknown, or that only the system records.</summary>
    public static readonly ErrorCode UnknownCancellationCause = new("TrainingSession.UnknownCancellationCause");

    /// <summary>A cancellation note is blank, or too long.</summary>
    public static readonly ErrorCode InvalidCancellationNote = new("TrainingSession.InvalidCancellationNote");

    /// <summary>A capacity is not a positive number of seats.</summary>
    public static readonly ErrorCode InvalidCapacity = new("TrainingSession.InvalidCapacity");

    /// <summary>A minimum number of participants is not a positive number.</summary>
    public static readonly ErrorCode InvalidMinimumParticipants = new("TrainingSession.InvalidMinimumParticipants");

    /// <summary>The minimum number of participants exceeds the seats of a session held in a room alone.</summary>
    public static readonly ErrorCode MinimumAboveCapacity = new("TrainingSession.MinimumAboveCapacity");

    /// <summary>The seats the guests of make-up classes leave in a room alone would no longer reach the minimum of participants.</summary>
    public static readonly ErrorCode GuestsLeaveTooFewSeats = new("TrainingSession.GuestsLeaveTooFewSeats");

    /// <summary>A part of a postal address is missing or too long.</summary>
    public static readonly ErrorCode InvalidAddress = new("TrainingSession.InvalidAddress");

    /// <summary>The name of a venue is too long.</summary>
    public static readonly ErrorCode InvalidVenueName = new("TrainingSession.InvalidVenueName");

    /// <summary>Instructions for reaching a place or a remote room are too long.</summary>
    public static readonly ErrorCode InvalidInstructions = new("TrainingSession.InvalidInstructions");

    /// <summary>The address of a remote room is not an absolute HTTPS address.</summary>
    public static readonly ErrorCode InvalidRemoteAccessUrl = new("TrainingSession.InvalidRemoteAccessUrl");

    /// <summary>
    /// A delivery configuration lacks a part its mode needs, or carries one its mode has no use for.
    /// </summary>
    public static readonly ErrorCode InvalidDelivery = new("TrainingSession.InvalidDelivery");

    /// <summary>A delivery mode was asked for by a name the domain does not know.</summary>
    public static readonly ErrorCode UnknownDeliveryMode = new("TrainingSession.UnknownDeliveryMode");

    /// <summary>A seat was asked for by a name the domain does not know.</summary>
    public static readonly ErrorCode UnknownSeat = new("TrainingSession.UnknownSeat");

    /// <summary>The note written with a reschedule is blank or too long.</summary>
    public static readonly ErrorCode InvalidRescheduleNote = new("TrainingSession.InvalidRescheduleNote");

    /// <summary>The change asked for is only allowed on a draft.</summary>
    public static readonly ErrorCode NotDraft = new("TrainingSession.NotDraft");

    /// <summary>The change asked for is only allowed on a published session.</summary>
    public static readonly ErrorCode NotPublished = new("TrainingSession.NotPublished");

    /// <summary>The session is canceled, and a canceled session no longer changes.</summary>
    public static readonly ErrorCode Canceled = new("TrainingSession.Canceled");

    /// <summary>
    /// The session is completed, every one of its occurrences having an outcome, and a completed session no
    /// longer changes (ADR 0145).
    /// </summary>
    public static readonly ErrorCode Completed = new("TrainingSession.Completed");

    /// <summary>
    /// Every occurrence of the session is over, and a session that is over is neither canceled nor
    /// taken back to a draft.
    /// </summary>
    public static readonly ErrorCode AlreadyOver = new("TrainingSession.AlreadyOver");

    /// <summary>A session that has begun can no longer return to draft.</summary>
    public static readonly ErrorCode AlreadyStarted = new("TrainingSession.AlreadyStarted");

    /// <summary>
    /// Only the current participants may attend this session after a training withdrawal.
    /// </summary>
    public static readonly ErrorCode SessionKeptForParticipants = new("TrainingSession.TrainingWithdrawn");

    /// <summary>
    /// The training this session delivers is not on offer — unpublished, withheld, gone, or given
    /// by a suspended trainer — so the session cannot be offered for it.
    /// </summary>
    public static readonly ErrorCode TrainingNotOnOffer = new("TrainingSession.TrainingNotOnOffer");

    /// <summary>A past enrollment prevents returning to draft or discarding the session.</summary>
    public static readonly ErrorCode EnrollmentHasBegun = new("TrainingSession.EnrollmentHasBegun");

    /// <summary>Somebody is enrolled in the session, so it can no longer be taken back to a draft.</summary>
    public static readonly ErrorCode HasParticipants = new("TrainingSession.HasParticipants");

    /// <summary>
    /// Somebody has enrolled, so the schedule no longer changes by an ordinary edit: a reschedule
    /// or a cancellation is what remains.
    /// </summary>
    public static readonly ErrorCode ScheduleFrozen = new("TrainingSession.ScheduleFrozen");

    /// <summary>Somebody has enrolled, so the delivery mode and the place no longer change.</summary>
    public static readonly ErrorCode DeliveryFrozen = new("TrainingSession.DeliveryFrozen");

    /// <summary>The enrollment period cannot change after the first enrollment or settlement.</summary>
    public static readonly ErrorCode EnrollmentPeriodFrozen = new("TrainingSession.EnrollmentPeriodFrozen");

    /// <summary>Somebody has enrolled, so the minimum number of participants no longer changes.</summary>
    public static readonly ErrorCode MinimumParticipantsFrozen = new("TrainingSession.MinimumParticipantsFrozen");

    /// <summary>The room's capacity would fall below the seats already taken or held in it.</summary>
    public static readonly ErrorCode CapacityBelowOccupancy = new("TrainingSession.CapacityBelowOccupancy");

    /// <summary>A planned reschedule was asked for less than forty-eight hours before the occurrence.</summary>
    public static readonly ErrorCode RescheduleNoticeTooShort = new("TrainingSession.RescheduleNoticeTooShort");

    /// <summary>The occurrence is over, and an occurrence that is over is never rescheduled.</summary>
    public static readonly ErrorCode OccurrenceAlreadyOver = new("TrainingSession.OccurrenceAlreadyOver");

    /// <summary>A reschedule names the schedule the occurrence already has.</summary>
    public static readonly ErrorCode RescheduleMovesNothing = new("TrainingSession.RescheduleMovesNothing");

    /// <summary>A reschedule would change how long the occurrence lasts.</summary>
    public static readonly ErrorCode RescheduleChangesDuration = new("TrainingSession.RescheduleChangesDuration");

    /// <summary>A reschedule named a reason that is neither planned nor unforeseen.</summary>
    public static readonly ErrorCode UnknownRescheduleReason = new("TrainingSession.UnknownRescheduleReason");

    /// <summary>
    /// The enrollment period stays as it is, and the session stays published, while a member of an earlier
    /// waiting list holds a seat before the opening.
    /// </summary>
    public static readonly ErrorCode SeatsHeldForPriority = new("TrainingSession.SeatsHeldForPriority");

    /// <summary>Enrollment has not opened yet.</summary>
    public static readonly ErrorCode EnrollmentNotOpen = new("TrainingSession.EnrollmentNotOpen");

    /// <summary>A late invitation needs a successful close and a future start.</summary>
    public static readonly ErrorCode LateAdmissionUnavailable = new("TrainingSession.LateAdmissionUnavailable");

    /// <summary>Former waiting members must be invited in order before a named member.</summary>
    public static readonly ErrorCode WaitingPriority = new("TrainingSession.WaitingPriority");

    /// <summary>The member already holds a live invitation to this session.</summary>
    public static readonly ErrorCode AlreadyInvited = new("TrainingSession.AlreadyInvited");

    /// <summary>There are no more members waiting for an invitation.</summary>
    public static readonly ErrorCode NobodyWaiting = new("TrainingSession.NobodyWaiting");

    /// <summary>Enrollment has closed.</summary>
    public static readonly ErrorCode EnrollmentClosed = new("TrainingSession.EnrollmentClosed");

    /// <summary>The session offers no seat of the kind asked for.</summary>
    public static readonly ErrorCode SeatNotOffered = new("TrainingSession.SeatNotOffered");

    /// <summary>Every seat in the room is taken.</summary>
    public static readonly ErrorCode SeatsExhausted = new("TrainingSession.SeatsExhausted");

    /// <summary>No seat of that kind is taken, so none can be given back.</summary>
    public static readonly ErrorCode NoSeatToRelease = new("TrainingSession.NoSeatToRelease");

    /// <summary>The occurrence has begun, and the seat a participant holds for it no longer changes.</summary>
    public static readonly ErrorCode OccurrenceStarted = new("TrainingSession.OccurrenceStarted");

    /// <summary>A change of seat was asked for less than forty-eight hours before the occurrence.</summary>
    public static readonly ErrorCode SeatChangeTooLate = new("TrainingSession.SeatChangeTooLate");

    /// <summary>The selected occurrences or the proposed trainer cannot be used.</summary>
    public static readonly ErrorCode InvalidReplacement = new("TrainingSession.InvalidReplacement");

    /// <summary>A colleague who agreed to teach a class holds it, so nobody else is asked to teach it.</summary>
    public static readonly ErrorCode HeldByAColleague = new("TrainingSession.HeldByAColleague");

    /// <summary>The class has begun, so its absence is no longer taken back, and it is no longer asked back or given up.</summary>
    public static readonly ErrorCode TrainerSettled = new("TrainingSession.TrainerSettled");

    /// <summary>The occurrence has begun: it is no longer removed or canceled, and moves only by a reschedule.</summary>
    public static readonly ErrorCode OccurrenceBegun = new("TrainingSession.OccurrenceBegun");

    /// <summary>Nothing else is given or still to come, so the whole session is canceled instead.</summary>
    public static readonly ErrorCode LastOccurrence = new("TrainingSession.LastOccurrence");

    /// <summary>
    /// The reason for a change of venue is missing or too long.
    /// </summary>
    public static readonly ErrorCode InvalidVenueChangeReason = new("TrainingSession.InvalidVenueChangeReason");

    /// <summary>
    /// The occurrence is already held in the place it was to move to.
    /// </summary>
    public static readonly ErrorCode VenueUnchanged = new("TrainingSession.VenueUnchanged");

    /// <summary>
    /// The session is remote: none of its occurrences has a place to change.
    /// </summary>
    public static readonly ErrorCode NoVenueToChange = new("TrainingSession.NoVenueToChange");

    /// <summary>
    /// The occurrence has begun, and is no longer moved to another place.
    /// </summary>
    public static readonly ErrorCode VenueChangeTooLate = new("TrainingSession.VenueChangeTooLate");

    /// <summary>
    /// The occurrence awaits a new date, which comes before its place.
    /// </summary>
    public static readonly ErrorCode OccurrenceAwaitsNewDate = new("TrainingSession.OccurrenceAwaitsNewDate");
}
