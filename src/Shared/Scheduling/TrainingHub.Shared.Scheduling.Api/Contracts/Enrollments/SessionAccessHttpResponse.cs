namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// How a participant gets into the session from their seat: the place for a seat in the room, the
/// remote room for a seat in the remote room (ADR 0138).
/// </summary>
/// <remarks>
/// Only the holder of a confirmed enrollment reads it, inside their own enrollment. The open offer
/// never carries any of it (ADR 0128).
/// </remarks>
public sealed class SessionAccessHttpResponse
{
    /// <summary>What the place is called, when it has a name.</summary>
    public string? VenueName { get; init; }

    /// <summary>The place's street and number.</summary>
    public string? Street { get; init; }

    /// <summary>The place's postal code.</summary>
    public string? PostalCode { get; init; }

    /// <summary>The place's city.</summary>
    public string? City { get; init; }

    /// <summary>What to know to get into the place.</summary>
    public string? OnsiteInstructions { get; init; }

    /// <summary>The remote room's address.</summary>
    public string? RemoteUrl { get; init; }

    /// <summary>What to know before opening the remote room.</summary>
    public string? RemoteInstructions { get; init; }
}
