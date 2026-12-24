namespace TrainingHub.Shared.Application.Notifications;

/// <summary>The reserved place and the terms shown in a private waiting list invitation.</summary>
/// <param name="SessionId">The session for which the place is reserved.</param>
/// <param name="EntryId">The recipient's waiting list entry.</param>
/// <param name="StartsAt">
/// The first scheduled occurrence's start, or <see langword="null"/> while every occurrence awaits
/// a new date.
/// </param>
/// <param name="AmountIncludingVat">The price for the whole session, including VAT.</param>
/// <param name="Deadline">The exclusive deadline for accepting the offer.</param>
public sealed record SeatOfferDetails(
    Guid SessionId,
    Guid EntryId,
    DateTimeOffset? StartsAt,
    decimal AmountIncludingVat,
    DateTimeOffset Deadline)
{
    /// <summary>The invitation is for a remote seat.</summary>
    public bool Remote { get; init; }

    /// <summary>The trainer invited the member after enrollment closed, whether or not they were waiting (ENR-61).</summary>
    public bool LateInvitation { get; init; }

    /// <summary>
    /// The instant enrollment opens to everybody, only when the seat is held before it, thanks to an earlier
    /// request (WAI-12).
    /// </summary>
    public DateTimeOffset? OpensToEverybodyAt { get; init; }
}
