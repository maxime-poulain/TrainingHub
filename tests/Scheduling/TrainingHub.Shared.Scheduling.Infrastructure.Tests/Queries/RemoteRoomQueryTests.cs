using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// The remote room as it is when its change is announced, read through the real model: its address,
/// its instructions and when the session ends, or nothing when there is no room to join (ADR 0139).
/// </summary>
public sealed class RemoteRoomQueryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A published session with a remote room, answers the room and the end of its last day.
    /// </summary>
    [Fact]
    public async Task APublishedSessionWithARoom_AnswersTheRoomAndItsEnd()
    {
        var session = await StoreAsync(Sessions.Published(Deliveries.Hybrid()));

        var room = await AskAsync(session.Id);

        room.Should().Be(new RemoteRoomDto(
            "https://meet.example.com/room-1",
            null,
            session.Occurrences.Single().Schedule.EndsAt));
    }

    /// <summary>
    /// A session on site, a draft and an unknown session, answer no room.
    /// </summary>
    [Fact]
    public async Task NoRoomToJoin_AnswersNothing()
    {
        var onsite = await StoreAsync(Sessions.Published(Deliveries.Onsite()));
        var draft = await StoreAsync(Sessions.ReadyDraft(Deliveries.Remote()));

        (await AskAsync(onsite.Id)).Should().BeNull();
        (await AskAsync(draft.Id)).Should().BeNull();
        (await AskAsync(TrainingSessionId.Generate())).Should().BeNull();
    }

    /// <summary>
    /// The former slot of a day postponed without a new date ends nothing: the room is announced
    /// until the last day that kept its date ends, and to nobody while every day awaits a new one
    /// (ENR-52, NOT-19, #310).
    /// </summary>
    [Fact]
    public async Task ADayPostponedWithoutANewDate_IsNoEndToAnnounceTheRoomUntil()
    {
        var planned = Sessions.PublishedOverTwoDays();
        var days = planned.Session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(planned.Session, planned.Calendar, days[1].Id, Moments.Now)
            .ShouldBeSuccess();
        var session = await StoreAsync(planned);

        (await AskAsync(session.Id)).Should().Be(new RemoteRoomDto(
            "https://meet.example.com/room-1",
            null,
            days[0].Schedule.EndsAt));

        await using (var context = _store.OpenSession())
        {
            var stored = (await new TrainingSessionRepository(context).GetByIdAsync(session.Id))!;
            var calendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(stored.TrainerId))!;
            TrainingSessionPlanningDomainService.PostponeWithoutDate(stored, calendar, days[0].Id, Moments.Now).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await AskAsync(session.Id)).Should().BeNull();
    }

    private async Task<TrainingSession> StoreAsync(PlannedSession planned)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(planned.Calendar);
        new TrainingSessionRepository(context).Add(planned.Session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return planned.Session;
    }

    private async Task<RemoteRoomDto?> AskAsync(TrainingSessionId sessionId)
    {
        await using var context = _store.OpenSession();

        return await new RemoteRoomQuery(context).GetByTrainingSessionIdAsync(sessionId.Value);
    }
}
