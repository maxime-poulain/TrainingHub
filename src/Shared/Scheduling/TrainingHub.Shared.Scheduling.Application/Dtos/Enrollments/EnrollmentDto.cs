using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// An enrollment as its participant reads it.
/// </summary>
public sealed record EnrollmentDto
{
    /// <summary>Reviewable entries and receipts on the owner's detail only.</summary>
    public IReadOnlyList<AttendanceReceiptDto> AttendanceReviews { get; init; } = [];

    /// <summary>Current participation counts on the owner's detail only.</summary>
    public ParticipationSummaryDto? Participation { get; init; }

    /// <summary>On the owner's detail only, the current evidence that can be printed.</summary>
    public AttendanceStatementDto? Statement { get; init; }

    /// <summary>The survey that invites this enrollment or has its answer, or <see langword="null"/> (ADR 0220).</summary>
    public FeedbackInvitationDto? Feedback { get; init; }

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
    /// Every change of seat the participant made for one occurrence, oldest first (ADR 0142). The
    /// seat held on each occurrence is read on <see cref="EnrollmentSessionDto.Occurrences"/>.
    /// </summary>
    public IReadOnlyList<EnrollmentSeatChangeDto> SeatChanges { get; init; } = [];

    /// <summary>What the session cost when the participant enrolled, frozen there.</summary>
    public required TrainingSessionPriceDto AgreedPrice { get; init; }

    /// <summary>
    /// What the training was called when the participant enrolled, kept there (ADR 0185), or
    /// <see langword="null"/> on an enrollment taken before titles were kept. What the Catalog
    /// calls the training now is read on <see cref="EnrollmentSessionDto.TrainingTitle"/>.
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
    /// What withdrawing now would give back, or <see langword="null"/> when the seat can no longer
    /// be given back and when the session is free, where there is nothing to say (ADR 0227).
    /// </summary>
    public WithdrawalRefundDto? WithdrawalRefund { get; init; }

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
    /// has yet to end. The former slot of an occurrence awaiting a new date is no scheduled end (ADR 0186).
    /// </summary>
    public bool IsActive { get; init; }

    /// <summary>
    /// Whether the enrollment holds its seat with nothing left to attend until a date is set: it is
    /// confirmed, its session is published, no scheduled end is ahead and an occurrence awaits a
    /// new date. Never true of an active enrollment (ADR 0186).
    /// </summary>
    public bool AwaitsNewDates { get; init; }

    /// <summary>When the participant gave the seat back, or <see langword="null"/>.</summary>
    public DateTimeOffset? WithdrawnAt { get; init; }

    /// <summary>When the participant left after teaching started.</summary>
    public DateTimeOffset? LeftAt { get; init; }

    /// <summary>Whether the participant can permanently leave the session now.</summary>
    public bool CanLeave { get; init; }

    /// <summary>Whether this enrollment can still be transferred to another eligible session.</summary>
    public bool CanTransfer { get; init; }

    /// <summary>The revision open for a reply, absent outside the window or after a reply.</summary>
    public Guid? ReconfirmationScheduleId { get; init; }

    /// <summary>Whether the participant has replied for the current schedule.</summary>
    public bool Reconfirmed { get; init; }

    /// <summary>
    /// When the enrollment ended with its canceled session, the instant of that cancellation
    /// (ADR 0135), or <see langword="null"/>.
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
    /// The practical needs the participant shares for this session, for them alone, or
    /// <see langword="null"/> when they share none.
    /// </summary>
    public OwnAccommodationsDto? Accommodations { get; init; }

    /// <summary>
    /// The session the enrollment is for, as its participant reads it; <see langword="null"/> only
    /// on the way, between the read of the enrollment and the read of its session.
    /// </summary>
    public EnrollmentSessionDto? Session { get; init; }

    /// <summary>Whether a late transfer already lost the refund of a withdrawal, before it is described.</summary>
    internal bool RefundLostByTransfer { get; init; }

    /// <summary>Absence declarations by occurrence, for this participant only.</summary>
    internal IReadOnlyDictionary<Guid, string> AbsenceStatuses { get; init; } = new Dictionary<Guid, string>();

    /// <summary>When each occurrence the participant declined was declined, by occurrence.</summary>
    internal IReadOnlyDictionary<Guid, DateTimeOffset> DeclinedOccurrences { get; init; } = new Dictionary<Guid, DateTimeOffset>();

    /// <summary>What the participant asked to make up, oldest first, on their own detail only (ADR 0200).</summary>
    public IReadOnlyList<MakeUpDto> MakeUps { get; init; } = [];

    /// <summary>The absences they may ask to make up now, oldest first, on their own detail only (ADR 0200).</summary>
    public IReadOnlyList<MakeUpOpportunityDto> MakeUpOpportunities { get; init; } = [];

    /// <summary>Every break the participant asked for, before the latest is described.</summary>
    internal IReadOnlyCollection<ParticipationBreak> BreaksTaken { get; init; } = [];

    /// <summary>The last break the participant asked for, whatever became of it, or null (ADR 0199).</summary>
    public ParticipationBreakDto? ParticipationBreak { get; init; }

    /// <summary>Whether the participant may ask for a break now: none is open, and a class can be missed before another.</summary>
    public bool CanRequestBreak { get; init; }

    /// <summary>Whether returning now would give a class back to the participant.</summary>
    public bool CanReturnFromBreak { get; init; }

    /// <summary>The last reply, compared with the current schedule before publication.</summary>
    public Guid? ReconfirmedScheduleId { get; init; }
}
