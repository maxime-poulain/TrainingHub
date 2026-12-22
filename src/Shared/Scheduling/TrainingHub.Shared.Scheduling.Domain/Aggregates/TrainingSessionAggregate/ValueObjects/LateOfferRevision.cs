using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>The terms of a specific late invitation as displayed to its recipient.</summary>
public sealed class LateOfferRevision : ValueObject
{
    /// <summary>The reference exchanged with the member.</summary>
    public string Reference { get; }

    private LateOfferRevision(string reference) => Reference = reference;

    /// <summary>A missing or malformed reference cannot confirm a late offer.</summary>
    public static bool TryFrom(string? reference, [NotNullWhen(true)] out LateOfferRevision? revision)
    {
        revision = reference is { Length: 64 } && reference.All(char.IsAsciiHexDigitUpper)
            ? new LateOfferRevision(reference) : null;
        return revision is not null;
    }

    /// <summary>Calculate the current terms from the session when exchanging an invitation.</summary>
    public static LateOfferRevision For(TrainingSession session, LateApproval approval)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(approval);
        return For(approval.OfferId, approval.Seat == DeliveryChoice.Remote, session.Price!.AmountIncludingVat,
            session.Occurrences.Select(day => (day.Schedule.StartsAt, day.Schedule.EndsAt, day.AwaitsNewDate)));
    }

    /// <summary>Bind consent to this invitation and its displayed terms, independent of other bookings.</summary>
    public static LateOfferRevision For(WaitingEntryId offerId, bool remote, decimal total,
        IEnumerable<(DateTimeOffset Start, DateTimeOffset End, bool Postponed)> dates)
    {
        ArgumentNullException.ThrowIfNull(offerId);
        ArgumentNullException.ThrowIfNull(dates);
        var terms = JsonSerializer.SerializeToUtf8Bytes(new
        {
            offerId.Value,
            remote,
            // Equal euro totals can have different decimal scales after a round trip through storage.
            TotalCents = decimal.ToInt64(total * 100m),
            Dates = dates.Select(day => new { Start = day.Start.UtcTicks, End = day.End.UtcTicks, day.Postponed })
                .OrderBy(day => day.Start).ThenBy(day => day.End).ThenBy(day => day.Postponed)
        });
        return new LateOfferRevision(Convert.ToHexString(SHA256.HashData(terms)));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Reference;
    }
}
