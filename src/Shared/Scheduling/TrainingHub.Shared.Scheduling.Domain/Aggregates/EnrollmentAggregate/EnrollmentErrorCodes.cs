using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

/// <summary>
/// Everything that can go wrong with an enrollment, named by the aggregate that owns the rule
/// (ADR 0015). What the session refuses — no seat left, enrollment closed — keeps the session's
/// own codes.
/// </summary>
public static class EnrollmentErrorCodes
{
    /// <summary>The member already holds a seat in this session.</summary>
    public static readonly ErrorCode AlreadyEnrolled = new("Enrollment.AlreadyEnrolled");

    /// <summary>The session trainer has already refused this participant.</summary>
    public static readonly ErrorCode RefusedByTheTrainer = new("Enrollment.RefusedByTheTrainer");

    /// <summary>The trainer must choose a recognized conduct motive.</summary>
    public static readonly ErrorCode InvalidMotive = new("Enrollment.InvalidMotive");

    /// <summary>Only Other requires and accepts a short explanation.</summary>
    public static readonly ErrorCode InvalidExplanation = new("Enrollment.InvalidExplanation");

    /// <summary>The trainer of the session asked to enroll in it.</summary>
    public static readonly ErrorCode OwnSession = new("Enrollment.OwnSession");

    /// <summary>The member has not proved the address every notice about the enrollment goes to.</summary>
    public static readonly ErrorCode UnverifiedParticipant = new("Enrollment.UnverifiedParticipant");

    /// <summary>The enrollment no longer holds a seat, so there is nothing to give back.</summary>
    public static readonly ErrorCode NotActive = new("Enrollment.NotActive");

    /// <summary>The session's first occurrence has begun, and the seat can no longer be given back.</summary>
    public static readonly ErrorCode SessionStarted = new("Enrollment.SessionStarted");

    /// <summary>An enrollment was asked to end with its session, and the session was not canceled.</summary>
    public static readonly ErrorCode SessionNotCanceled = new("Enrollment.SessionNotCanceled");

    /// <summary>A change of seat was built that takes the participant to the seat they already hold.</summary>
    public static readonly ErrorCode SeatUnchanged = new("Enrollment.SeatUnchanged");
}
