using System.Security.Cryptography;
using System.Text.Json;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// A session as anybody may read it before enrolling: when, how, where, at what price, and how
/// many seats are left (ADR 0128).
/// </summary>
/// <remarks>
/// What only a participant needs is left out: the street, how to get in, the remote room's
/// address. So is everything only the trainer reads: the minimum, the history of moves.
/// </remarks>
public sealed class OfferedSessionDto
{
    /// <summary>The session.</summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// Fingerprint of the terms the member reviews. Other people taking seats change availability
    /// but leave the dates and delivery intact. Admission rechecks availability separately.
    /// </summary>
    public string OfferRevision
    {
        get
        {
            var terms = JsonSerializer.SerializeToUtf8Bytes(new
            {
                Id,
                Mode,
                VenueName,
                City,
                Price.AmountExcludingVat,
                Price.VatRate,
                Dates = Occurrences.Select(day => new { Start = day.StartsAt.UtcTicks, End = day.EndsAt.UtcTicks, day.Postponed, day.MovedToCity, day.MovedToVenue })
            });
            return Convert.ToHexString(SHA256.HashData(terms));
        }
    }

    /// <summary>The session's occurrences, the earliest first.</summary>
    public required IReadOnlyList<SessionOccurrenceDto> Occurrences { get; init; }

    /// <summary>How the session is delivered: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.</summary>
    public required string Mode { get; init; }

    /// <summary>What the place is called, when the session has one and it has a name.</summary>
    public string? VenueName { get; init; }

    /// <summary>The city of the place, when the session has one.</summary>
    public string? City { get; init; }

    /// <summary>What a seat costs.</summary>
    public required TrainingSessionPriceDto Price { get; init; }

    /// <summary>When enrollment opens.</summary>
    public required DateTimeOffset EnrollmentOpensAt { get; init; }

    /// <summary>When enrollment closes.</summary>
    public required DateTimeOffset EnrollmentClosesAt { get; init; }

    /// <summary>
    /// The seats left in the room, or <see langword="null"/> when the session has no room. A remote
    /// seat is never counted: a session whose <see cref="Mode"/> has a remote room always has one.
    /// </summary>
    public int? OnsiteSeatsLeft { get; init; }
}
