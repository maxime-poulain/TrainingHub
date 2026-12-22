namespace TrainingHub.Shared.Application.Notifications;

/// <summary>What a trainer is told when rooms their session is booked in are closed (ADR 0205).</summary>
/// <param name="Title">The training's title, or <see langword="null"/> when none was found.</param>
/// <param name="TrainingSessionId">The session, whose page lets the trainer act.</param>
/// <param name="FirstDay">The first closed day, in Brussels.</param>
/// <param name="LastDay">The last closed day, in Brussels.</param>
/// <param name="Classes">The classes booked in a closed room, soonest first.</param>
public sealed record RoomClosureNotice(
    string? Title, Guid TrainingSessionId, DateOnly FirstDay, DateOnly LastDay, IReadOnlyList<ClassInClosedRoom> Classes);

/// <summary>One class booked in a closed room.</summary>
/// <param name="RoomCode">The room.</param>
/// <param name="StartsAt">When the class starts.</param>
public sealed record ClassInClosedRoom(string RoomCode, DateTimeOffset StartsAt);
