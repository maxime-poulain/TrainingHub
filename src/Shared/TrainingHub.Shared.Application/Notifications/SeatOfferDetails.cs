namespace TrainingHub.Shared.Application.Notifications;

/// <summary>The reserved place and the terms shown in a private waiting list invitation.</summary>
/// <param name="SessionId">The session for which the place is reserved.</param>
/// <param name="EntryId">The recipient's waiting list entry.</param>
/// <param name="StartsAt">The first occurrence's scheduled start.</param>
/// <param name="AmountIncludingVat">The price for the whole session, including VAT.</param>
/// <param name="Deadline">The exclusive deadline for accepting the offer.</param>
public sealed record SeatOfferDetails(
    Guid SessionId,
    Guid EntryId,
    DateTimeOffset StartsAt,
    decimal AmountIncludingVat,
    DateTimeOffset Deadline);
