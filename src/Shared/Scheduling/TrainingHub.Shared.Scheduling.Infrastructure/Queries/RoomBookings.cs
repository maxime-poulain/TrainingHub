using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>The classes that hold a managed room: dated, in a published session.</summary>
internal static class RoomBookings
{
    internal static IQueryable<RoomBooking> All(SchedulingDbContext context) =>
        from session in Appointments.Published(context)
        from day in session.Occurrences
        where day.PostponedAt == null
        select new RoomBooking
        {
            Session = session,
            Day = day,
            // A class held elsewhere books that room, and leaves its session's own (ADR 0195).
            Room = EF.Property<string?>(day, "RoomCode") ?? EF.Property<string?>(session, "RoomCode")
        };

    /// <summary>The classes still to start in one of the rooms, in part or in full during the period.</summary>
    internal static IQueryable<RoomBooking> StillToStart(
        SchedulingDbContext context, IReadOnlyCollection<string> rooms, DateTimeOffset from, DateTimeOffset until, DateTimeOffset now) =>
        All(context).Where(booking => rooms.Contains(booking.Room)
            && booking.Day.Schedule.StartsAt < until && booking.Day.Schedule.EndsAt > from && booking.Day.Schedule.StartsAt > now);
}

/// <summary>One class and the room it holds.</summary>
internal sealed class RoomBooking
{
    /// <summary>The session.</summary>
    public required TrainingSession Session { get; init; }

    /// <summary>The class.</summary>
    public required TrainingOccurrence Day { get; init; }

    /// <summary>The code of the room, or <see langword="null"/> or empty when it is no managed room.</summary>
    public required string? Room { get; init; }
}
