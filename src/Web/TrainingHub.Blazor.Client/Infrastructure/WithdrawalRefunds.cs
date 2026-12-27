using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Infrastructure;

/// <summary>
/// Whether what a page read about the refund of a withdrawal still holds (ADR 0227).
/// </summary>
public static class WithdrawalRefunds
{
    /// <summary>
    /// Whether the refund the API announced is still due. The API decides; the clock only withdraws
    /// a promise whose deadline passed while the page stayed open.
    /// </summary>
    /// <param name="refund">What the API said a withdrawal would give back, if anything.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Whether the member can still be told they would be refunded.</returns>
    public static bool IsStillDue(this WithdrawalRefundHttpResponse? refund, DateTimeOffset now) =>
        refund is { AmountDue: not null } && (refund.Deadline is not { } deadline || now <= deadline);
}
