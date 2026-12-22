namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// A session as anybody reads it before enrolling: when, how, where, at what price, and how many
/// seats are left (ADR 0128).
/// </summary>
/// <remarks>
/// Neither the street, nor how to get in, nor the remote room's address: those are for whoever
/// holds a seat. Nor what only the trainer reads — the minimum, the history of moves.
/// </remarks>
public sealed class OfferedSessionHttpResponse
{
    /// <summary>The session, to enroll in.</summary>
    public required Guid Id { get; init; }

    /// <summary>Identifies the delivery, dates and price shown before a transfer.</summary>
    public required string OfferRevision { get; init; }

    /// <summary>The session's occurrences, the earliest first.</summary>
    public required IReadOnlyList<SessionOccurrenceHttpResponse> Occurrences { get; init; }

    /// <summary>How the session is delivered: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>.</summary>
    public required string Mode { get; init; }

    /// <summary>What the place is called, when the session has one and it has a name.</summary>
    public string? VenueName { get; init; }

    /// <summary>The city of the place, when the session has one.</summary>
    public string? City { get; init; }

    /// <summary>What a seat costs.</summary>
    public required TrainingSessionPriceHttpResponse Price { get; init; }

    /// <summary>When enrollment opens; it may have opened already.</summary>
    public required DateTimeOffset EnrollmentOpensAt { get; init; }

    /// <summary>When enrollment closes.</summary>
    public required DateTimeOffset EnrollmentClosesAt { get; init; }

    /// <summary>
    /// The seats left in the room, or <see langword="null"/> when the session has no room. A remote
    /// seat is never counted: a session whose mode has a remote room always has one.
    /// </summary>
    public int? OnsiteSeatsLeft { get; init; }
}
