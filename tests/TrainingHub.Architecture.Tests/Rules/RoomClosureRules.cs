using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>What a closed room refuses, and what it leaves alone (ADR 0205).</summary>
public sealed class RoomClosureRules
{
    private const string Decision =
        "a room can be closed for whole days; no new booking enters them, and the classes already there stay until somebody moves or cancels them";

    /// <summary>Every booking of a room, reads its closures under the lock.</summary>
    /// <remarks>
    /// A use case that locked the room and compared the classes alone would book a closed room, and
    /// nothing in its answer would say so. One method compares both, so whoever locks a room calls it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0205", Decision)]
    public void EveryBookingOfARoom_ReadsItsClosures()
    {
        const string check = "CheckAsync";
        var door = $"{typeof(RoomReservation).FullName}.{check}";
        var checking = Callers(nameof(RoomReservation), check);

        Callers(nameof(ITrainingSessionRepository), nameof(ITrainingSessionRepository.LockRoomAsync))
            .Selected("use case that locks a room")
            .Where(locker => !locker.StartsWith($"{typeof(RoomClosureChange).FullName}.", StringComparison.Ordinal))
            .Except(checking, StringComparer.Ordinal)
            .Select(locker => $"{locker} locks a room without {nameof(RoomReservation)}.{check}, so it can book a closed one")
            .Concat(Callers(nameof(ITrainingSessionRepository), nameof(ITrainingSessionRepository.GetRoomBookingsAsync))
                .Selected("reader of a room's bookings")
                .Where(reader => reader != door)
                .Select(reader => $"{reader} compares a room's bookings by itself, and its closures are read elsewhere"))
            .Concat(Callers(nameof(ITrainingSessionRepository), nameof(ITrainingSessionRepository.GetRoomClosuresAsync))
                .Contains(door, StringComparer.Ordinal)
                ? []
                : [$"{door} no longer reads the closures of the room"])
            .ShouldHold();
    }

    /// <summary>No closure, changes a session.</summary>
    /// <remarks>
    /// Closing a room says which classes are concerned. Moving or canceling one is a decision about
    /// the people who come to it, and it stays with whoever can weigh that.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0205", Decision)]
    public void NoClosure_ChangesASession()
        => Callers(nameof(ITrainingSessionRepository), nameof(ITrainingSessionRepository.Update))
            .Selected("use case that saves a session")
            .Where(writer => writer.Contains("RoomClosure", StringComparison.Ordinal))
            .Select(writer => $"{writer} saves a training session, and a closure shows the classes it concerns without touching them")
            .ShouldHold();

    private static string[] Callers(string type, string member)
        => [.. CompiledCalls.To(Solution.Backend, type, member).Select(caller => $"{caller.Owner}.{caller.Name}").Distinct()];
}
