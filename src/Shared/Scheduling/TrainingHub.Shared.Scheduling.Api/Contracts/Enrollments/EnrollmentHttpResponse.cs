using TrainingHub.Shared.Scheduling.Api.Contracts.Feedback;
using TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;
using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// One of the caller's enrollments, as its participant reads it.
/// </summary>
public sealed class EnrollmentHttpResponse
{
    /// <summary>Reviewable entries and receipts on the owner's detail only.</summary>
    public IReadOnlyList<AttendanceReceiptHttpResponse> AttendanceReviews { get; init; } = [];

    /// <summary>Current participation counts on the owner's detail only.</summary>
    public EnrollmentParticipationSummaryHttpResponse? Participation { get; init; }

    /// <summary>On the owner's detail only, the current evidence that can be printed.</summary>
    public AttendanceStatementHttpResponse? Statement { get; init; }

    /// <summary>The survey that asks for this participant's opinion or has it, or <see langword="null"/>.</summary>
    public FeedbackInvitationHttpResponse? Feedback { get; init; }

    /// <summary>The enrollment.</summary>
    public required Guid Id { get; init; }

    /// <summary>The session followed.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>
    /// The kind of seat taken when enrolling, <c>Onsite</c> or <c>Remote</c>: the seat held on every
    /// occurrence the participant did not change it for.
    /// </summary>
    public required string Seat { get; init; }

    /// <summary>
    /// Every change of seat the participant made for one occurrence, oldest first; empty when they
    /// changed none (ADR 0142).
    /// </summary>
    public required IReadOnlyList<EnrollmentSeatChangeHttpResponse> SeatChanges { get; init; }

    /// <summary>The price agreed to when enrolling, which the session's later price does not move.</summary>
    public required TrainingSessionPriceHttpResponse AgreedPrice { get; init; }

    /// <summary>
    /// What the training was called when the participant enrolled, which a later rename or the
    /// training's deletion does not move (ADR 0185), or <see langword="null"/> on an enrollment
    /// taken before titles were kept. What the catalog calls the training now is read on
    /// <see cref="EnrollmentSessionHttpResponse.TrainingTitle"/>.
    /// </summary>
    public string? AgreedTitle { get; init; }

    /// <summary>
    /// The prerequisites the participant declared to meet when they took the seat, as they read them,
    /// which a later change of the training does not move (ADR 0203), or <see langword="null"/> when
    /// none were asked for.
    /// </summary>
    public string? ConfirmedPrerequisites { get; init; }

    /// <summary>When the participant confirmed them, present with the text.</summary>
    public DateTimeOffset? PrerequisitesConfirmedAt { get; init; }

    /// <summary>The transfer that started this enrollment, shared with the previous enrollment.</summary>
    public Guid? IncomingTransferId { get; init; }

    /// <summary>The transfer that ended this enrollment, shared with the next enrollment.</summary>
    public Guid? OutgoingTransferId { get; init; }

    /// <summary>
    /// Full refund due in euros including VAT, or null when no full entitlement is established.
    /// This amount does not indicate a payment.
    /// </summary>
    public decimal? FullRefundDue { get; init; }

    /// <summary>
    /// What withdrawing now would give back, or null when the seat can no longer be given back and
    /// when the session is free. Whoever is told of an amount here says so when they withdraw.
    /// </summary>
    public WithdrawalRefundHttpResponse? WithdrawalRefund { get; init; }

    /// <summary>Partial refund in euros including VAT, established from the undelivered instruction.</summary>
    public decimal? PartialRefundDue { get; init; }

    /// <summary>Whether evidence of the instruction delivered is still needed.</summary>
    public bool RefundPending { get; init; }

    /// <summary>When the participant enrolled.</summary>
    public required DateTimeOffset EnrolledAt { get; init; }

    /// <summary>Where the enrollment stands: <c>Confirmed</c>, <c>Withdrawn</c>, <c>Left</c>, <c>Refused</c>, <c>Excluded</c>, or <c>Canceled</c> with its session.</summary>
    public required string Status { get; init; }

    /// <summary>
    /// Whether the enrollment is confirmed in a published session whose last scheduled occurrence
    /// has yet to end. The former slot of a postponed occurrence is no scheduled end.
    /// </summary>
    public required bool IsActive { get; init; }

    /// <summary>
    /// Whether the enrollment holds its seat with nothing left to attend until a date is set: it is
    /// confirmed, its session is published, no scheduled end is ahead and an occurrence awaits a
    /// new date. Never true of an active enrollment.
    /// </summary>
    public required bool AwaitsNewDates { get; init; }

    /// <summary>When the participant withdrew, or <see langword="null"/> while they have not.</summary>
    public DateTimeOffset? WithdrawnAt { get; init; }

    /// <summary>When the participant left after teaching started.</summary>
    public DateTimeOffset? LeftAt { get; init; }

    /// <summary>Whether the participant can permanently leave the session now.</summary>
    public bool CanLeave { get; init; }

    /// <summary>The last break the participant asked for, whatever became of it, or null.</summary>
    public ParticipationBreakHttpResponse? ParticipationBreak { get; init; }

    /// <summary>What the participant asked to make up in another session, oldest first, on the owner's detail only.</summary>
    public IReadOnlyList<MakeUpHttpResponse> MakeUps { get; init; } = [];

    /// <summary>The absences the participant may ask to make up now, on the owner's detail only.</summary>
    public IReadOnlyList<MakeUpOpportunityHttpResponse> MakeUpOpportunities { get; init; } = [];

    /// <summary>Whether the participant may ask for a break now, for the classes whose <c>canTakeBreak</c> is true.</summary>
    public bool CanRequestBreak { get; init; }

    /// <summary>Whether returning now would give at least one class back to the participant.</summary>
    public bool CanReturnFromBreak { get; init; }

    /// <summary>Whether this enrollment can still be transferred to another eligible session.</summary>
    public bool CanTransfer { get; init; }

    /// <summary>The revision open for a reply, absent outside the window or after a reply.</summary>
    public Guid? ReconfirmationScheduleId { get; init; }

    /// <summary>Whether the participant has replied for the current schedule.</summary>
    public bool Reconfirmed { get; init; }

    /// <summary>
    /// When the enrollment was canceled with its session, the instant the session was canceled,
    /// or <see langword="null"/> while it has not been.
    /// </summary>
    public DateTimeOffset? CanceledAt { get; init; }

    /// <summary>When the exclusion took effect, if applicable.</summary>
    public DateTimeOffset? ExcludedAt { get; init; }

    /// <summary>Prorated amount due including VAT. Null on an exclusion means pending confirmation.</summary>
    public decimal? ExclusionRefundDue { get; init; }

    /// <summary>Whether the handover and signature permit release of the established amount.</summary>
    public bool CanPayExclusionRefund { get; init; }

    /// <summary>Last day to sign the document in Brussels, if it was delivered.</summary>
    public DateOnly? SignatureDeadline { get; init; }

    /// <summary>When the trainer refused this enrollment, if applicable.</summary>
    public DateTimeOffset? RefusedAt { get; init; }

    /// <summary>
    /// The trainer the refused participant may write to through the catalog, or null when nobody
    /// refused them or when that trainer has no public page (ADR 0208).
    /// </summary>
    public Guid? RefusedByTrainerId { get; init; }

    /// <summary>
    /// The practical needs the caller shares for this session, or <see langword="null"/> when they
    /// share none. Only the participant reads them here.
    /// </summary>
    public OwnAccommodationsHttpResponse? Accommodations { get; init; }

    /// <summary>
    /// The session the enrollment is for — which training, when, how, where, and whether it still
    /// takes place — or <see langword="null"/> if it could not be read.
    /// </summary>
    public EnrollmentSessionHttpResponse? Session { get; init; }
}
