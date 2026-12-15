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

    /// <summary>The seats left on site, or <see langword="null"/> when the session offers none.</summary>
    public int? OnsiteSeatsLeft { get; init; }

    /// <summary>The seats left remotely, or <see langword="null"/> when the session offers none.</summary>
    public int? RemoteSeatsLeft { get; init; }
}
