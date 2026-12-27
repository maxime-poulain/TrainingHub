namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>What a participant would be owed if they withdrew now. No payment is made.</summary>
public sealed class WithdrawalRefundHttpResponse
{
    /// <summary>The full agreed price in euros including VAT, or null when nothing would be refunded.</summary>
    public decimal? AmountDue { get; init; }

    /// <summary>
    /// The last instant a withdrawal is refunded, past or ahead. Null when none counts: every class
    /// awaits a new date, or a late transfer already lost the refund.
    /// </summary>
    public DateTimeOffset? Deadline { get; init; }

    /// <summary>
    /// Whether the participant came from another session once a withdrawal from that one was no
    /// longer refunded, so that this one never is.
    /// </summary>
    public required bool LostByTransfer { get; init; }
}
