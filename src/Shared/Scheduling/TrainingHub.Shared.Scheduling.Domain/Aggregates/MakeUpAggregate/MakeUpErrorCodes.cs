using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;

/// <summary>
/// Everything that can go wrong with a make-up class, named by the aggregate that owns the rule
/// (ADR 0015). What the host session refuses keeps the session's own codes.
/// </summary>
public static class MakeUpErrorCodes
{
    /// <summary>The class was not recorded as given, or the participant is not marked absent on it.</summary>
    public static readonly ErrorCode NotAnAbsence = new("MakeUp.NotAnAbsence");

    /// <summary>The participant did not report their absence before the class began.</summary>
    public static readonly ErrorCode AbsenceNotReported = new("MakeUp.AbsenceNotReported");

    /// <summary>More than ninety days separate the missed class from the present or from the class named.</summary>
    public static readonly ErrorCode TooLate = new("MakeUp.TooLate");

    /// <summary>A request or a booking is already open for this absence.</summary>
    public static readonly ErrorCode AlreadyOpen = new("MakeUp.AlreadyOpen");

    /// <summary>The participant already attended a make-up for this absence.</summary>
    public static readonly ErrorCode AlreadyMadeUp = new("MakeUp.AlreadyMadeUp");

    /// <summary>The class named belongs to another training, or to a session the participant is enrolled in.</summary>
    public static readonly ErrorCode InvalidHost = new("MakeUp.InvalidHost");

    /// <summary>The participant already has a make-up place in the class named, for another absence.</summary>
    public static readonly ErrorCode PlaceAlreadyHeld = new("MakeUp.PlaceAlreadyHeld");

    /// <summary>The request, the proposal or the date of the class is no longer the one that was read.</summary>
    public static readonly ErrorCode Changed = new("MakeUp.Changed");

    /// <summary>The time to confirm the proposal has passed.</summary>
    public static readonly ErrorCode ProposalExpired = new("MakeUp.ProposalExpired");

    /// <summary>The make-up class has started and can no longer be canceled.</summary>
    public static readonly ErrorCode ClassStarted = new("MakeUp.ClassStarted");

    /// <summary>The three proposals of this missed class have been used.</summary>
    public static readonly ErrorCode NoProposalLeft = new("MakeUp.NoProposalLeft");
}
