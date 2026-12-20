using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;

/// <summary>
/// Everything that can go wrong with an attendance sheet, named by the aggregate that owns the
/// rule (ADR 0015).
/// </summary>
public static class AttendanceSheetErrorCodes
{
    /// <summary>The session has no such occurrence.</summary>
    public static readonly ErrorCode UnknownOccurrence = new("AttendanceSheet.UnknownOccurrence");

    /// <summary>The session was never held on that day: it is not published, or it was canceled before the day began.</summary>
    public static readonly ErrorCode DayNotHeld = new("AttendanceSheet.DayNotHeld");

    /// <summary>The session was not canceled during this occurrence.</summary>
    public static readonly ErrorCode NotInterrupted = new("AttendanceSheet.NotInterrupted");

    /// <summary>The occurrence has not started, so no mark can be taken.</summary>
    public static readonly ErrorCode NotStarted = new("AttendanceSheet.NotStarted");

    /// <summary>The occurrence has not ended, so the sheet cannot be closed.</summary>
    public static readonly ErrorCode NotOver = new("AttendanceSheet.NotOver");

    /// <summary>The day already has its outcome, which never changes.</summary>
    public static readonly ErrorCode AlreadyHasOutcome = new("AttendanceSheet.AlreadyHasOutcome");

    /// <summary>The delay after which a day nobody attested is presumed given has not passed.</summary>
    public static readonly ErrorCode NotYetPresumable = new("AttendanceSheet.NotYetPresumable");

    /// <summary>The enrollment holds no seat on that day, so it is not on the sheet.</summary>
    public static readonly ErrorCode UnknownParticipant = new("AttendanceSheet.UnknownParticipant");

    /// <summary>The name is not a mark a trainer takes: Present, Late or Absent.</summary>
    public static readonly ErrorCode UnknownMark = new("AttendanceSheet.UnknownMark");

    /// <summary>The name is not a cause for a day not given: TrainerUnavailable, VenueUnavailable or Other.</summary>
    public static readonly ErrorCode UnknownCause = new("AttendanceSheet.UnknownCause");

    /// <summary>The stored or given parts do not make an outcome a day can have.</summary>
    public static readonly ErrorCode InvalidOutcome = new("AttendanceSheet.InvalidOutcome");

    /// <summary>Score outside zero through ten.</summary>
    public static readonly ErrorCode InvalidScore = new("AttendanceSheet.InvalidScore");

    /// <summary>A low score or Other needs an explanation.</summary>
    public static readonly ErrorCode MissingComment = new("AttendanceSheet.MissingComment");

    /// <summary>The conduct motive is unknown.</summary>
    public static readonly ErrorCode InvalidMotive = new("AttendanceSheet.InvalidMotive");

    /// <summary>The occurrence no longer accepts evaluations.</summary>
    public static readonly ErrorCode EvaluationClosed = new("AttendanceSheet.EvaluationClosed");

    /// <summary>Only a present or late participant can be evaluated.</summary>
    public static readonly ErrorCode AttendanceRequired = new("AttendanceSheet.AttendanceRequired");

    /// <summary>Attendance recording is closed for this occurrence.</summary>
    public static readonly ErrorCode RecordingClosed = new("AttendanceSheet.RecordingClosed");

    /// <summary>The correction must replace a recorded mark with a different mark.</summary>
    public static readonly ErrorCode InvalidCorrection = new("AttendanceSheet.InvalidCorrection");

    /// <summary>An administrative correction requires a reason of 1 to 500 characters.</summary>
    public static readonly ErrorCode InvalidCorrectionReason = new("AttendanceSheet.InvalidCorrectionReason");

    /// <summary>Only an administrator can change this mark.</summary>
    public static readonly ErrorCode MarkLocked = new("AttendanceSheet.MarkLocked");

    /// <summary>Enter an observation of 1 to 500 characters.</summary>
    public static readonly ErrorCode InvalidObservation = new("AttendanceSheet.InvalidObservation");

    /// <summary>Record attendance before adding an observation.</summary>
    public static readonly ErrorCode MarkRequired = new("AttendanceSheet.MarkRequired");
}
