namespace TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;

/// <summary>What the administration writes to close rooms.</summary>
/// <param name="Rooms">The codes of the rooms. A site is closed by naming all of its rooms.</param>
/// <param name="FirstDay">The first closed day, in Brussels.</param>
/// <param name="LastDay">The last closed day, in Brussels.</param>
/// <param name="Reason">Why, for the administration alone.</param>
public sealed record RoomClosureRequest(IReadOnlyList<string> Rooms, DateOnly FirstDay, DateOnly LastDay, string Reason);
