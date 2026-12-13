using AwesomeAssertions;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// A trainer calendar written through its repository and read back through another session.
/// </summary>
public sealed class TrainerCalendarRepositoryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>A calendar comes back under its trainer, with every commitment it held.</summary>
    [Fact]
    public async Task ACalendar_ComesBackWithItsCommitments()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var session = TrainingSessionId.Generate();
        var first = TrainingOccurrenceId.Generate();
        var second = TrainingOccurrenceId.Generate();
        calendar.Reserve(session, first, Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();
        calendar.Reserve(session, second, Moments.ScheduleIn(days: 11), Moments.Now).ShouldBeSuccess();
        await AddAsync(calendar);

        var stored = await ReadAsync(calendar.Id);

        stored!.Id.Should().Be(calendar.Id);
        stored.Commitments.Should().Equal(
            CalendarCommitment.Create(session, first, Moments.ScheduleIn(days: 10)).ShouldBeSuccess(),
            CalendarCommitment.Create(session, second, Moments.ScheduleIn(days: 11)).ShouldBeSuccess());
    }

    /// <summary>
    /// A stored calendar still refuses an overlap: what it read back is what the rule runs on.
    /// </summary>
    [Fact]
    public async Task AStoredCalendar_StillRefusesAnOverlap()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        calendar.Reserve(TrainingSessionId.Generate(), TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
        await AddAsync(calendar);

        var stored = await ReadAsync(calendar.Id);

        stored!.Reserve(
                TrainingSessionId.Generate(),
                TrainingOccurrenceId.Generate(),
                Moments.ScheduleIn(days: 10, hours: 1),
                Moments.Now)
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);
    }

    /// <summary>A commitment added to, moved in and released from a stored calendar is written.</summary>
    [Fact]
    public async Task ChangesToAStoredCalendar_AreWritten()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        var session = TrainingSessionId.Generate();
        var released = TrainingOccurrenceId.Generate();
        var moved = TrainingOccurrenceId.Generate();
        var added = TrainingOccurrenceId.Generate();
        calendar.Reserve(session, released, Moments.ScheduleIn(days: 10), Moments.Now).ShouldBeSuccess();
        calendar.Reserve(session, moved, Moments.ScheduleIn(days: 11), Moments.Now).ShouldBeSuccess();
        await AddAsync(calendar);

        await using (var context = _store.OpenSession())
        {
            var repository = new TrainerCalendarRepository(context);
            var stored = await repository.GetByTrainerIdAsync(calendar.Id);

            stored!.Release(released).ShouldBeSuccess();
            stored.Move(moved, Moments.ScheduleIn(days: 12), Moments.Now).ShouldBeSuccess();
            stored.Reserve(session, added, Moments.ScheduleIn(days: 13), Moments.Now).ShouldBeSuccess();

            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var reread = await ReadAsync(calendar.Id);
        reread!.Commitments.Should().BeEquivalentTo(
        [
            CalendarCommitment.Create(session, moved, Moments.ScheduleIn(days: 12)).ShouldBeSuccess(),
            CalendarCommitment.Create(session, added, Moments.ScheduleIn(days: 13)).ShouldBeSuccess(),
        ]);
    }

    /// <summary>A trainer who was never committed to anything has no calendar.</summary>
    [Fact]
    public async Task ATrainerWithoutACalendar_AnswersNone()
        => (await ReadAsync(UserId.Generate())).Should().BeNull();

    /// <summary>
    /// A calendar that was removed between its read and its write is a lost race, said in the
    /// kernel's words.
    /// </summary>
    [Fact]
    public async Task ACalendarChangedUnderTheUnitOfWork_IsAConcurrencyConflict()
    {
        var calendar = TrainerCalendar.OpenFor(UserId.Generate());
        await AddAsync(calendar);

        await using var context = _store.OpenSession();
        var repository = new TrainerCalendarRepository(context);
        var stored = await repository.GetByTrainerIdAsync(calendar.Id);
        await _store.ExecuteAsync($"""DELETE FROM "TrainerCalendar" """);

        stored!.Reserve(TrainingSessionId.Generate(), TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10), Moments.Now)
            .ShouldBeSuccess();
        repository.Update(stored);
        var save = () => new SchedulingUnitOfWork(context).SaveChangesAsync();

        await save.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    private async Task AddAsync(TrainerCalendar calendar)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<TrainerCalendar?> ReadAsync(UserId trainerId)
    {
        await using var context = _store.OpenSession();

        return await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainerId);
    }
}
