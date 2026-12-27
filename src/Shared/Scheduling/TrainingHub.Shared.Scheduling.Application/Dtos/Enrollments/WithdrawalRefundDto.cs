namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>What a participant would be owed if they withdrew now, for them to read before they decide (ADR 0227).</summary>
/// <param name="AmountDue">The full agreed price including VAT, or <see langword="null"/> when nothing would be refunded.</param>
/// <param name="Deadline">
/// The last instant a withdrawal is refunded, past or ahead, or <see langword="null"/> when none
/// counts: every class awaits a new date, or a late transfer already lost the refund.
/// </param>
/// <param name="LostByTransfer">Whether they came from another session too late to be refunded for that one.</param>
public sealed record WithdrawalRefundDto(decimal? AmountDue, DateTimeOffset? Deadline, bool LostByTransfer);
