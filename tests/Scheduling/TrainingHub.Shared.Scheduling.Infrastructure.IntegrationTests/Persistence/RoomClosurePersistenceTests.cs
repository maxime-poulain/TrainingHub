using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RoomClosureAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// SES-34. A closure and a booking of the same room at the same moment, on SQL Server: the lock of the room
/// puts one after the other, so the booking is either affected or refused, and never unnoticed (ADR 0205).
/// </summary>
public sealed class RoomClosurePersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly DateOnly ClassDay = DateOnly.FromDateTime(Moments.ScheduleIn(30).StartsAt.Date);

    /// <summary>The booking that holds the room first is among the classes the closure finds.</summary>
    [Fact]
    public async Task ABookingThatComesFirst_IsFoundByTheClosureThatWaitedForIt()
    {
        var room = RoomCode.Create("RACE-1").ShouldBeSuccess();
        var planned = InRoom(room);
        await using var booking = database.OpenScope();
        await using var closing = database.OpenScope();
        await using var held = await Get<ITrainingSessionRepository>(booking).LockRoomAsync(room);

        var closure = CloseAsync(closing, room);
        await ShouldStillWaitAsync(closure);
        await StoreAsync(booking, planned);
        await held.CommitAsync(CancellationToken.None);

        (await closure).Should().ContainSingle().Which.Id.Should().Be(planned.Session.Id);
    }

    /// <summary>The closure that holds the room first refuses the booking that waited for it.</summary>
    [Fact]
    public async Task AClosureThatComesFirst_RefusesTheBookingThatWaitedForIt()
    {
        var room = RoomCode.Create("RACE-2").ShouldBeSuccess();
        var planned = InRoom(RoomCode.Create("USUAL-2").ShouldBeSuccess());
        await using (var seed = database.OpenScope())
        {
            await StoreAsync(seed, planned);
        }

        await using var closing = database.OpenScope();
        await using var booking = database.OpenScope();
        await using var held = await Get<ITrainingSessionRepository>(closing).LockRoomAsync(room);

        var move = MoveAsync(booking, planned.Session, room);
        await ShouldStillWaitAsync(move);
        await StoreAsync(closing, Closure(room));
        await held.CommitAsync(CancellationToken.None);

        (await move).ShouldContainError(RoomClosureErrorCodes.RoomClosed);
    }

    /// <summary>Two closures that share rooms, written in opposite orders, never wait for each other.</summary>
    [Fact]
    public async Task ClosuresThatShareRooms_NeverDeadlock()
    {
        var rooms = Enumerable.Range(1, 5).Select(number => $"SHARED-{number}").ToArray();
        var attempts = Enumerable.Range(0, 6).Select(async turn =>
        {
            await using var scope = database.OpenScope();
            var change = new RoomClosureChange(Get<IRoomClosureRepository>(scope), Get<ITrainingSessionRepository>(scope),
                new Administrator(), Get<ISchedulingUnitOfWork>(scope), new StoppedClock());

            return await change.DeclareAsync(RoomClosureId.Generate(), new RoomClosureRequest(
                turn % 2 == 0 ? rooms : [.. rooms.Reverse()], ClassDay, ClassDay, "New ventilation."), CancellationToken.None);
        });

        (await Task.WhenAll(attempts)).Should().AllSatisfy(result => result.ShouldBeSuccess());

        await using var verify = database.OpenScope();
        (await Get<ITrainingSessionRepository>(verify).GetRoomClosuresAsync(RoomCode.Create("SHARED-3").ShouldBeSuccess(),
            Moments.ScheduleIn(30).StartsAt, Moments.ScheduleIn(30).EndsAt)).Should().HaveCount(6);
    }

    /// <summary>The version of the closure lets one of two liftings through.</summary>
    [Fact]
    public async Task TwoLiftings_OnlyOneIsStored()
    {
        var closure = Closure(RoomCode.Create("RACE-3").ShouldBeSuccess());
        await using (var seed = database.OpenScope())
        {
            await StoreAsync(seed, closure);
        }

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        foreach (var scope in new[] { first, second })
        {
            var stored = (await Get<IRoomClosureRepository>(scope).GetByIdAsync(closure.Id))!;
            stored.Lift(UserId.Generate(), Moments.Now).ShouldBeSuccess();
            Get<IRoomClosureRepository>(scope).Update(stored);
        }

        await Get<ISchedulingUnitOfWork>(first).SaveChangesAsync();
        var late = () => Get<ISchedulingUnitOfWork>(second).SaveChangesAsync();

        await late.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    // Long enough for the other side to reach the lock, which it cannot pass while this one holds it.
    private static async Task ShouldStillWaitAsync(Task waiting)
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        waiting.IsCompleted.Should().BeFalse("the room is locked");
    }

    private static async Task<IReadOnlyList<TrainingSession>> CloseAsync(AsyncServiceScope scope, RoomCode room)
    {
        await using var roomLock = await Get<ITrainingSessionRepository>(scope).LockRoomAsync(room);
        var closure = Closure(room);

        return await Get<IRoomClosureRepository>(scope).GetAffectedSessionsAsync(closure.Rooms, closure.Period, Moments.Now);
    }

    private static async Task<Result> MoveAsync(AsyncServiceScope scope, TrainingSession session, RoomCode room)
    {
        var day = session.Occurrences.Single();
        var change = new OccurrenceVenueChange(Get<ITrainingSessionRepository>(scope), Get<ITrainerCalendarRepository>(scope),
            new Administrator(), Get<ISchedulingUnitOfWork>(scope), new StoppedClock());

        return await change.ChangeAsync(new ChangeOccurrenceVenueRequest(session.Id.Value, day.Id.Value, day.Schedule.StartsAt,
            new TrainingLocationParts { RoomCode = room.Value, Street = "Rue de la Loi 16", PostalCode = "1000", City = "Brussels" },
            12, "A smaller group."), true, CancellationToken.None);
    }

    private static async Task StoreAsync(AsyncServiceScope scope, RoomClosure closure)
    {
        Get<IRoomClosureRepository>(scope).Add(closure);
        await Get<ISchedulingUnitOfWork>(scope).SaveChangesAsync();
    }

    private static async Task StoreAsync(AsyncServiceScope scope, PlannedSession planned)
    {
        Get<ITrainingSessionRepository>(scope).Add(planned.Session);
        Get<ITrainerCalendarRepository>(scope).Add(planned.Calendar);
        await Get<ISchedulingUnitOfWork>(scope).SaveChangesAsync();
    }

    private static RoomClosure Closure(RoomCode room) => RoomClosure.Declare(
        RoomClosureId.Generate(),
        ClosedRooms.Create([room]).ShouldBeSuccess(),
        ClosurePeriod.Create(ClassDay, ClassDay).ShouldBeSuccess(),
        ClosureReason.Create("New ventilation.").ShouldBeSuccess(),
        UserId.Generate(), Moments.Now).ShouldBeSuccess();

    private static PlannedSession InRoom(RoomCode room) => Sessions.Published(DeliveryIn(room));

    private static DeliveryConfiguration DeliveryIn(RoomCode room) => DeliveryConfiguration.Create(DeliveryMode.Onsite,
        TrainingLocation.Create(Deliveries.Location().Address, roomCode: room).ShouldBeSuccess(), Deliveries.Seats(12)).ShouldBeSuccess();

    private static T Get<T>(AsyncServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Moments.Now;
    }

    private sealed class Administrator : ICurrentUserService
    {
        public Guid UserId { get; } = Guid.NewGuid();
        public bool CanActForCenter => true;
        public bool IsTrainer => false;
        public Guid TrainerId => throw new InvalidOperationException("The administrator is no trainer.");
    }
}
