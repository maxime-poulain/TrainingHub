using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>The trainer's decision survives the end of the private reservation.</summary>
public sealed class LateApproval : Entity<LateApprovalId>
{
    /// <summary>The private offer this decision authorized.</summary>
    public WaitingEntryId OfferId { get; private set; }

    /// <summary>The seat the member can accept.</summary>
    public DeliveryChoice Seat { get; private set; }

    /// <summary>The resulting enrollment. The approval never duplicates its participant's account.</summary>
    public EnrollmentId? EnrollmentId { get; private set; }

    /// <summary>The session owner at the time of approval.</summary>
    public TrainerId ApprovedBy { get; private set; }

    /// <summary>When the trainer authorized the exception.</summary>
    public DateTimeOffset ApprovedAt { get; private set; }

    /// <summary>When the member accepted, if they enrolled through this invitation.</summary>
    public DateTimeOffset? AcceptedAt { get; private set; }

    private LateApproval(LateApprovalId id, WaitingEntryId offerId,
        DeliveryChoice seat, TrainerId approvedBy, DateTimeOffset approvedAt)
        : base(id)
    {
        OfferId = offerId;
        Seat = seat;
        ApprovedBy = approvedBy;
        ApprovedAt = approvedAt;
    }

    internal static LateApproval For(WaitingEntry entry, DeliveryChoice seat, TrainerId trainer, DateTimeOffset now)
        => new(LateApprovalId.Generate(), entry.Id, seat, trainer, now);

    internal void Accept(EnrollmentId enrollmentId, DateTimeOffset now)
    {
        EnrollmentId = enrollmentId;
        AcceptedAt = now;
    }
}
