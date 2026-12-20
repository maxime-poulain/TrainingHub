namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>The established entitlement or a pending evidence check. Neither represents a payment.</summary>
/// <param name="FullRefundDue">Full price including VAT. Zero identifies a free session.</param>
/// <param name="PartialRefundDue">Prorated amount including VAT.</param>
/// <param name="RefundPending">The available records cannot yet establish delivery.</param>
public sealed record EnrollmentRefundDto(decimal? FullRefundDue, decimal? PartialRefundDue, bool RefundPending);
