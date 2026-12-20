using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;

/// <summary>
/// Everything that can go wrong with a trainer's calendar, named by the aggregate that owns the
/// rule (ADR 0015).
/// </summary>
public static class TrainerCalendarErrorCodes
{
    /// <summary>The trainer is already committed to another occurrence during that time.</summary>
    public static readonly ErrorCode Overlap = new("TrainerCalendar.Overlap");

    /// <summary>The calendar already holds a commitment for that occurrence.</summary>
    public static readonly ErrorCode AlreadyReserved = new("TrainerCalendar.AlreadyReserved");

    /// <summary>The remaining time is too short to travel between places.</summary>
    public static readonly ErrorCode InsufficientTravelTime = new("TrainerCalendar.InsufficientTravelTime");

    /// <summary>The trainer is unavailable for this occurrence.</summary>
    public static readonly ErrorCode Unavailable = new("TrainerCalendar.Unavailable");

    /// <summary>The interval is empty, reversed or already over.</summary>
    public static readonly ErrorCode InvalidUnavailability = new("TrainerCalendar.InvalidUnavailability");
}
