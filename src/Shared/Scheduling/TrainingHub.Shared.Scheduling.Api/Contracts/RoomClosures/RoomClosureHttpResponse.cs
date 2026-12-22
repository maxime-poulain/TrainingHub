namespace TrainingHub.Shared.Scheduling.Api.Contracts.RoomClosures;

/// <summary>A period during which rooms cannot be booked, with the classes still booked in them.</summary>
public sealed class RoomClosureHttpResponse
{
    /// <summary>The closure.</summary>
    public required Guid Id { get; init; }

    /// <summary>The codes of the rooms.</summary>
    public required IReadOnlyList<string> Rooms { get; init; }

    /// <summary>The first closed day, in Brussels.</summary>
    public required DateOnly FirstDay { get; init; }

    /// <summary>The last closed day, in Brussels.</summary>
    public required DateOnly LastDay { get; init; }

    /// <summary>Why the rooms are closed.</summary>
    public required string Reason { get; init; }

    /// <summary>Who recorded it, or null when their account states no name.</summary>
    public string? DeclaredBy { get; init; }

    /// <summary>When it was recorded.</summary>
    public required DateTimeOffset DeclaredAt { get; init; }

    /// <summary>Who lifted it, or null when nobody did or their account states no name.</summary>
    public string? LiftedBy { get; init; }

    /// <summary>When it was lifted, or null while it holds.</summary>
    public DateTimeOffset? LiftedAt { get; init; }

    /// <summary>Whether it can still be lifted: not lifted yet, and its last day has not passed.</summary>
    public required bool InForce { get; init; }

    /// <summary>The classes still to start in one of the rooms during the closure, soonest first. None once it is lifted.</summary>
    public required IReadOnlyList<AffectedClassHttpResponse> AffectedClasses { get; init; }
}

/// <summary>A class booked in a closed room. It stays there until somebody moves, postpones or cancels it.</summary>
public sealed class AffectedClassHttpResponse
{
    /// <summary>Its session.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The class.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>What the catalog calls the training, or null when it no longer holds it.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>The room it is booked in.</summary>
    public required string RoomCode { get; init; }

    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it ends.</summary>
    public required DateTimeOffset EndsAt { get; init; }
}
