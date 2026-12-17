namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// How a participant gets into the session from their seat: the place, for a seat in the room; the
/// remote room, for a seat in the remote room (ADR 0138).
/// </summary>
/// <remarks>
/// Read by the holder of a confirmed enrollment alone, and only for the kind of seat they hold;
/// <see cref="Projections.SessionAccess.For"/> is the one place that decides it. The open offer never
/// carries any of it (ADR 0128).
/// </remarks>
public sealed record SessionAccessDto
{
    /// <summary>What the place is called, when it has a name.</summary>
    public string? VenueName { get; init; }

    /// <summary>The place's street and number.</summary>
    public string? Street { get; init; }

    /// <summary>The place's postal code.</summary>
    public string? PostalCode { get; init; }

    /// <summary>The place's city.</summary>
    public string? City { get; init; }

    /// <summary>What to know to get into the place: a floor, a badge, a door.</summary>
    public string? OnsiteInstructions { get; init; }

    /// <summary>The remote room's address, an absolute HTTPS URL.</summary>
    public string? RemoteUrl { get; init; }

    /// <summary>What to know before opening the remote room.</summary>
    public string? RemoteInstructions { get; init; }
}
