using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;

/// <summary>
/// A period during which rooms cannot be booked, as the administration recorded it (ADR 0205).
/// </summary>
/// <remarks>
/// A closure refuses new bookings and leaves the existing ones alone: a class already booked in the
/// room stays where it is until its organizer moves, postpones or cancels it.
/// </remarks>
public sealed class RoomClosure : AggregateRoot<RoomClosureId>
{
    /// <summary>The rooms closed.</summary>
    public ClosedRooms Rooms { get; private set; }

    /// <summary>The days they are closed.</summary>
    public ClosurePeriod Period { get; private set; } = null!;

    /// <summary>Why, for the administration alone.</summary>
    public ClosureReason Reason { get; private set; } = null!;

    /// <summary>The account that recorded the closure.</summary>
    public UserId DeclaredBy { get; private set; }

    /// <summary>When it was recorded.</summary>
    public DateTimeOffset DeclaredAt { get; private set; }

    /// <summary>The account that lifted the closure, or <see langword="null"/> while nobody has.</summary>
    public UserId? LiftedBy { get; private set; }

    /// <summary>When the closure was lifted, or <see langword="null"/> while it holds.</summary>
    public DateTimeOffset? LiftedAt { get; private set; }

    private RoomClosure(RoomClosureId id, ClosedRooms rooms, UserId declaredBy) : base(id)
    {
        Rooms = rooms;
        DeclaredBy = declaredBy;
    }

    /// <summary>Closes rooms for a period, which may have begun already.</summary>
    /// <param name="id">The identifier of the closure.</param>
    /// <param name="rooms">The rooms.</param>
    /// <param name="period">The days.</param>
    /// <param name="reason">Why.</param>
    /// <param name="declaredBy">The account that records it.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The closure, or a refusal when its last day has passed.</returns>
    public static Result<RoomClosure> Declare(
        RoomClosureId id, ClosedRooms rooms, ClosurePeriod period, ClosureReason reason, UserId declaredBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(rooms);
        ArgumentNullException.ThrowIfNull(period);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(declaredBy);

        if (period.EndsAt <= now)
        {
            return Result<RoomClosure>.Failure(RoomClosureErrorCodes.AlreadyOver,
                "The last day of this closure has passed.");
        }

        var closure = new RoomClosure(id, rooms, declaredBy)
        {
            Period = period,
            Reason = reason,
            DeclaredAt = now
        };
        closure.AddDomainEvent(new RoomClosureDeclaredDomainEvent(id, rooms, period));

        return Result<RoomClosure>.Success(closure);
    }

    /// <summary>Opens the rooms again before the period ends.</summary>
    /// <param name="liftedBy">The account that lifts the closure.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>Success, or a refusal when it was lifted before or has run its course.</returns>
    public Result Lift(UserId liftedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(liftedBy);

        if (LiftedAt is not null)
        {
            return Result.Failure(RoomClosureErrorCodes.AlreadyLifted, "These rooms were already reopened.");
        }

        if (Period.EndsAt <= now)
        {
            return Result.Failure(RoomClosureErrorCodes.AlreadyOver, "The last day of this closure has passed.");
        }

        LiftedBy = liftedBy;
        LiftedAt = now;

        return Result.Success();
    }
}
