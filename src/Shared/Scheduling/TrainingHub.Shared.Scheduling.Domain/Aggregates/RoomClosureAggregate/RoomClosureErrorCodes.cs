using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;

/// <summary>
/// Everything that can go wrong with a room closure, named by the aggregate that owns the rule
/// (ADR 0015).
/// </summary>
public static class RoomClosureErrorCodes
{
    /// <summary>No room was named, or too many.</summary>
    public static readonly ErrorCode InvalidRooms = new("RoomClosure.InvalidRooms");

    /// <summary>The last day comes before the first, or the calendar cannot hold the days.</summary>
    public static readonly ErrorCode InvalidPeriod = new("RoomClosure.InvalidPeriod");

    /// <summary>The reason says nothing or too much.</summary>
    public static readonly ErrorCode InvalidReason = new("RoomClosure.InvalidReason");

    /// <summary>The last day of the closure has passed.</summary>
    public static readonly ErrorCode AlreadyOver = new("RoomClosure.AlreadyOver");

    /// <summary>The closure was lifted before.</summary>
    public static readonly ErrorCode AlreadyLifted = new("RoomClosure.AlreadyLifted");

    /// <summary>A booking was asked for while its room is closed.</summary>
    public static readonly ErrorCode RoomClosed = new("RoomClosure.RoomClosed");
}
