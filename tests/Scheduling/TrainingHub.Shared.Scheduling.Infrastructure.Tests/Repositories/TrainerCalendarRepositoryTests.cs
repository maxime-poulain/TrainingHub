using AwesomeAssertions;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// A trainer calendar written through its repository and read back through another session.
/// </summary>
/// <remarks>
/// A commitment changes only alongside a session, through <c>TrainingSessionPlanningDomainService</c>
/// (ADR 0117), so its commitments are made by planning occurrences of sessions of its trainer.
/// Those sessions stay in memory: what is written and read here is the calendar.
/// </remarks>
public sealed class TrainerCalendarRepositoryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>A pending invitation round-trips with its schedule and transfers only on acceptance.</summary>
    [Fact]
    public async Task Replacement_PersistsTheInvitationAndBothCalendars()
    {
        var (session, initial) = Sessions.Published();
        var candidate = TrainerCalendar.OpenFor(TrainerId.Generate());
        var alternative = Moments.ScheduleIn(31);
        TrainingSessionPlanningDomainService.ProposeReplacement(session, candidate, UserId.Generate(),
            [session.OnlyOccurrenceId()], Moments.Now, alternative).ShouldBeSuccess();
        await using (var write = _store.OpenSession())
        {
            write.TrainingSessions.Add(session);
            write.TrainerCalendars.Add(initial);
            await write.SaveChangesAsync();
        }

        await using (var answer = _store.OpenSession())
        {
            var sessions = new TrainingSessionRepository(answer);
            var calendars = new TrainerCalendarRepository(answer);
            var current = (await sessions.GetReplacementDutiesAsync(candidate.Id, Moments.Now)).Single();
            current.Id.Should().Be(session.Id);
            var owner = (await calendars.GetByTrainerIdAsync(initial.Id))!;
            var invitation = current.Replacements.Single();
            invitation.ProposedSchedule.Should().Be(alternative);
            invitation.Selection.Should().Equal(session.OnlyOccurrenceId());
            TrainingSessionPlanningDomainService.AnswerReplacement(current, candidate, invitation.Id, true, true,
                new Dictionary<TrainerId, TrainerCalendar> { [owner.Id] = owner }, Moments.Now, UserId.Generate()).ShouldBeSuccess();
            calendars.Update(owner);
            calendars.Add(candidate);
            sessions.Update(current);
            await answer.SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        var repository = new TrainingSessionRepository(read);
        var stored = (await repository.GetReplacementDutiesAsync(candidate.Id, Moments.Now)).Single();
        (await repository.GetReplacementDutiesAsync(candidate.Id, alternative.StartsAt)).Should().BeEmpty();
        (await repository.GetReplacementDutiesAsync(initial.Id, Moments.Now)).Should().BeEmpty();
        stored.Replacements.Single().Outcome.Should().Be(TrainerReplacement.Accepted);
        stored.Occurrences.Single().ReplacementTrainerId.Should().Be(candidate.Id);
        (await ReadAsync(initial.Id))!.Commitments.Should().BeEmpty();
        (await ReadAsync(candidate.Id))!.Commitments.Single().Schedule.Should().Be(alternative);
    }

    /// <summary>A calendar comes back under its trainer, with every commitment it held.</summary>
    [Fact]
    public async Task ACalendar_ComesBackWithItsCommitments()
    {
        var (session, calendar) = Sessions.Draft();
        var first = TrainingOccurrenceId.Generate();
        var second = TrainingOccurrenceId.Generate();
        Plan(session, calendar, first, Moments.ScheduleIn(days: 10)).ShouldBeSuccess();
        Plan(session, calendar, second, Moments.ScheduleIn(days: 11)).ShouldBeSuccess();
        await AddAsync(calendar);

        var stored = await ReadAsync(calendar.Id);

        stored!.Id.Should().Be(calendar.Id);
        stored.Commitments.Should().Equal(
            CalendarCommitment.Create(session.Id, first, Moments.ScheduleIn(days: 10)).ShouldBeSuccess(),
            CalendarCommitment.Create(session.Id, second, Moments.ScheduleIn(days: 11)).ShouldBeSuccess());
    }

    /// <summary>
    /// A stored calendar still refuses an overlap: what it read back is what the rule runs on.
    /// </summary>
    [Fact]
    public async Task AStoredCalendar_StillRefusesAnOverlap()
    {
        var (session, calendar) = Sessions.Draft();
        Plan(session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10)).ShouldBeSuccess();
        await AddAsync(calendar);

        var stored = await ReadAsync(calendar.Id);
        var (other, _) = Sessions.DraftFor(stored!);

        Plan(other, stored!, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10, hours: 1))
            .ShouldContainError(TrainerCalendarErrorCodes.Overlap);
    }

    /// <summary>A commitment added to, moved in and released from a stored calendar is written.</summary>
    [Fact]
    public async Task ChangesToAStoredCalendar_AreWritten()
    {
        var (session, calendar) = Sessions.Draft();
        var released = TrainingOccurrenceId.Generate();
        var moved = TrainingOccurrenceId.Generate();
        var added = TrainingOccurrenceId.Generate();
        Plan(session, calendar, released, Moments.ScheduleIn(days: 10)).ShouldBeSuccess();
        Plan(session, calendar, moved, Moments.ScheduleIn(days: 11)).ShouldBeSuccess();
        await AddAsync(calendar);

        await using (var context = _store.OpenSession())
        {
            var repository = new TrainerCalendarRepository(context);
            var stored = (await repository.GetByTrainerIdAsync(calendar.Id))!;

            TrainingSessionPlanningDomainService.RemoveOccurrence(session, stored, released, Moments.Now).ShouldBeSuccess();
            TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(
                    session, stored, moved, Moments.ScheduleIn(days: 12), Moments.Now)
                .ShouldBeSuccess();
            Plan(session, stored, added, Moments.ScheduleIn(days: 14)).ShouldBeSuccess();

            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var reread = await ReadAsync(calendar.Id);
        reread!.Commitments.Should().BeEquivalentTo(
        [
            CalendarCommitment.Create(session.Id, moved, Moments.ScheduleIn(days: 12)).ShouldBeSuccess(),
            CalendarCommitment.Create(session.Id, added, Moments.ScheduleIn(days: 14)).ShouldBeSuccess(),
        ]);
    }

    /// <summary>A trainer who was never committed to anything has no calendar.</summary>
    [Fact]
    public async Task ATrainerWithoutACalendar_AnswersNone()
        => (await ReadAsync(TrainerId.Generate())).Should().BeNull();

    /// <summary>
    /// A calendar that was removed between its read and its write is a lost race, said in the
    /// kernel's words.
    /// </summary>
    [Fact]
    public async Task ACalendarChangedUnderTheUnitOfWork_IsAConcurrencyConflict()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        await AddAsync(calendar);

        await using var context = _store.OpenSession();
        var repository = new TrainerCalendarRepository(context);
        var stored = await repository.GetByTrainerIdAsync(calendar.Id);
        await _store.ExecuteAsync($"""DELETE FROM "TrainerCalendar" """);

        var (session, _) = Sessions.DraftFor(stored!);
        Plan(session, stored!, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 10)).ShouldBeSuccess();
        repository.Update(stored!);
        var save = () => new SchedulingUnitOfWork(context).SaveChangesAsync();

        await save.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    /// <summary>Both documents retain the values needed for scheduling in another context.</summary>
    [Fact]
    public async Task TheCalendar_RetainsThePhysicalAddressAndPrivateIntervals()
    {
        var (_, calendar) = Sessions.ReadyDraft(Deliveries.Hybrid());
        var interval = Unavailability.Create(UnavailabilityId.Generate(), Moments.Now, Moments.Now.AddDays(1))
            .ShouldBeSuccess();
        calendar.DeclareUnavailability(interval, Moments.Now).ShouldBeSuccess();
        await AddAsync(calendar);

        var stored = await ReadAsync(calendar.Id);

        stored!.Commitments.Single().Address.Should().Be(Deliveries.Location().Address);
        stored.Unavailabilities.Should().Equal(interval);
    }

    /// <summary>A reversed interval in storage fails through the same factory as a new declaration.</summary>
    [Fact]
    public async Task AnInvalidStoredInterval_NamesItsColumn()
    {
        var (_, calendar) = Sessions.Draft();
        await AddAsync(calendar);
        const string broken = """[{"Id":"cb15af2c-e2b8-4136-9f63-cfa4906c9cec","StartsAt":"2027-03-03T08:00:00Z","EndsAt":"2027-03-02T08:00:00Z"}]""";
        await _store.ExecuteAsync($"""UPDATE "TrainerCalendar" SET "Unavailabilities" = {broken}""");

        var read = () => ReadAsync(calendar.Id);

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Unavailabilities*");
    }

    private static Result Plan(
        TrainingSession session, TrainerCalendar calendar, TrainingOccurrenceId occurrenceId, OccurrenceSchedule schedule)
        => TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, occurrenceId, schedule, Moments.Now);

    private async Task AddAsync(TrainerCalendar calendar)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<TrainerCalendar?> ReadAsync(TrainerId trainerId)
    {
        await using var context = _store.OpenSession();

        return await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainerId);
    }
}
