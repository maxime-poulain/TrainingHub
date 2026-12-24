using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// WAI-12 to WAI-14 and WAI-16 on SQL Server. A save of the worker writes the session it serves and every session whose
/// request it uses up, and a refusal writes every session whose request it ends, so the row version of one of them
/// settles each race (ADR 0213). Every rival commits between the reads of the other and its save.
/// </summary>
public sealed class WaitingPriorityPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private readonly TrainingId _training = TrainingId.Generate();
    private readonly UserId _zoe = UserId.Generate();
    private readonly UserId _marc = UserId.Generate();
    private DateTimeOffset _now = Priorities.Start;

    /// <summary>Two hosts serve the same session. One save wins, and the member has one seat held and one email.</summary>
    [Fact]
    public async Task TwoWorkers_OnOneSession_HoldOneSeatPerMember()
    {
        var (earlier, next) = await StoredAsync(seats: 2);

        var overtaken = () => ServeAsync(next, rival: () => ServeAsync(next));

        await overtaken.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadAsync(next)).WaitingEntries.OrderBy(entry => entry.Position).Select(entry => entry.Member).Should().Equal(_zoe, _marc);
        (await ReadAsync(earlier)).WaitingEntries.Should().BeEmpty();
        await ServeAsync(next);
        (await ReadAsync(next)).WaitingEntries.Should().HaveCount(2);
    }

    /// <summary>
    /// Two new sessions share nothing but the request they would both use. The version of the session it was made to
    /// lets one of them use it, and the other serves the next member. While that list still runs the request stays in
    /// it, so nothing but that version can tell.
    /// </summary>
    /// <param name="running">Whether the session they waited for is still to come.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoNewSessions_ServedTogether_HoldOneSeatPerMember(bool running)
    {
        var (_, first) = await StoredAsync(seats: 1, running);
        var second = Priorities.Next(_training, seats: 1);
        await StoreAsync(second);

        var overtaken = () => ServeAsync(second, rival: () => ServeAsync(first));

        await overtaken.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadAsync(first)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(_zoe);
        (await ReadAsync(second)).WaitingEntries.Should().BeEmpty();
        await ServeAsync(second);
        (await ReadAsync(second)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(_marc);
    }

    /// <summary>
    /// The member accepts while the worker offers the other seats. The version of the session lets the acceptance
    /// win, and the next poll serves the next member.
    /// </summary>
    [Fact]
    public async Task AnAcceptance_AheadOfTheWorker_KeepsItsSeat()
    {
        var (_, next) = await StoredAsync(seats: 1);
        await ServeAsync(next);
        await using (var scope = Compose().Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            var session = await context.TrainingSessions.SingleAsync(item => item.Id == next.Session.Id);
            TrainingSessionPlanningDomainService.ChangeDelivery(session, next.Calendar, Deliveries.Onsite(2), Priorities.Start).ShouldBeSuccess();
            await context.SaveChangesAsync();
        }

        var overtaken = () => ServeAsync(next, rival: () => AcceptAsync(next, _zoe));

        await overtaken.Should().ThrowAsync<ConcurrencyConflictException>();
        await ServeAsync(next);
        var served = await ReadAsync(next);
        served.Occupancy.Onsite.Should().Be(1);
        served.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(_marc);
    }

    /// <summary>
    /// The member gets a seat elsewhere, or erases their account, while the worker holds one for them. The version of
    /// the session they waited for refuses the worker's save, and the next poll passes them over.
    /// </summary>
    /// <param name="erased">Whether the account is erased, rather than enrolled elsewhere.</param>
    /// <param name="running">Whether the session they waited for is still to come.</param>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task AMemberWhoNoLongerWaits_AheadOfTheWorker_HoldsNoSeat(bool erased, bool running)
    {
        var (earlier, next) = await StoredAsync(seats: 1, running);
        var elsewhere = Priorities.Next(_training, opening: Priorities.Start.AddDays(-1));
        await StoreAsync(elsewhere);

        var overtaken = () => ServeAsync(next, rival: () => erased ? EraseAsync(_zoe) : EnrollAsync(elsewhere, _zoe));

        await overtaken.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadAsync(next)).WaitingEntries.Should().BeEmpty();
        await ServeAsync(next);
        (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(_marc);
        (await ReadAsync(earlier)).WaitingEntries.Should().HaveCount(running ? erased ? 1 : 2 : 0).And.OnlyContain(entry => entry.PrioritySpent);
    }

    /// <summary>
    /// A member holds an ordinary seat and one before an opening, declines the first and accepts the second at the same
    /// time. Both saves write both sessions, so the second reads again. Both answers then stand, whichever came first.
    /// </summary>
    /// <param name="refusalFirst">Whether the refusal commits first.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusalAndAnAcceptance_OfTheSameMember_BothStandInTheEnd(bool refusalFirst)
    {
        var (running, next) = await StoredAsync(seats: 1, running: true);
        await ServeAsync(next);
        await MakeRoomAsync(running, 3);

        if (refusalFirst)
        {
            var overtaken = () => TakeASeatAsync(next, _zoe, accept: true, async () => (await DeclineAsync(running, _zoe)).ShouldBeSuccess());
            await overtaken.Should().ThrowAsync<ConcurrencyConflictException>();
            await AcceptAsync(next, _zoe);
        }
        else
        {
            (await DeclineAsync(running, _zoe, () => AcceptAsync(next, _zoe))).ShouldBeFailure().Should().Equal(new Error(
                ErrorCodes.ConcurrencyConflict, "The waiting list changed while your choice was being saved. Read it again, then try again."));
            (await DeclineAsync(running, _zoe)).ShouldBeSuccess();
        }

        var left = await ReadAsync(next);
        left.WaitingEntries.Should().BeEmpty();
        left.Occupancy.Onsite.Should().Be(1);
        (await ReadAsync(running)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(_marc, "the seat went to him");
    }

    /// <summary>
    /// A refusal reaches the session where another seat is held while the trainer cancels it, which gives the request
    /// back. The refusal writes that session too, so it reads the cancellation and ends the request it gave back.
    /// </summary>
    [Fact]
    public async Task ARefusal_OvertakenByACancellationElsewhere_EndsTheRequestGivenBack()
    {
        var (running, next) = await StoredAsync(seats: 1, running: true);
        await ServeAsync(next);
        await MakeRoomAsync(running, 3);
        var offer = (await ReadAsync(running)).WaitingEntries.Single(entry => entry.Member == _zoe).Id;
        var overtaken = () => ChangeAsync(running, session => session.LeaveWaitingList(_zoe, offer, _now), () => ChangeAsync(next,
            session => TrainingSessionPlanningDomainService.Cancel(session, next.Calendar, Cancellations.ByTheTrainer(_now))));

        await overtaken.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which.RequestedAt.Should().NotBeNull();
        (await DeclineAsync(running, _zoe)).ShouldBeSuccess();

        (await ReadAsync(next)).WaitingEntries.Should().BeEmpty();
    }

    /// <summary>
    /// A seat held before an opening was left without an answer. The worker that sees it writes the list the member still
    /// stands in, so it meets the member who asks there again, and another worker. Whoever comes first, the former request
    /// is gone and the new one stays.
    /// </summary>
    /// <param name="first">Who commits first.</param>
    /// <param name="second">Who had read everything before that.</param>
    [Theory]
    [InlineData("Member", "Worker")]
    [InlineData("Worker", "Member")]
    [InlineData("Worker", "Worker")]
    public async Task ASilenceAndANewRequest_OfTheSameMember_KeepTheNewOneAlone(string first, string second)
    {
        var (running, next) = await StoredAsync(seats: 1, running: true);
        await ServeAsync(next);
        var asked = (await ReadAsync(running)).WaitingEntries.Single(entry => entry.Member == _zoe).Id;
        _now = Priorities.Start.AddDays(7).AddMinutes(1);
        (await ReadRequestAsync(running)).Should().BeNull("their silence ended it, and no worker saw it yet");
        Task ExpireAsync(Func<Task>? rival = null) => ChangeAsync(next, session => session.ExpireOffers(_now), rival);
        async Task CommitFirstAsync()
        {
            if (first == "Worker")
            {
                await ExpireAsync();
            }
            else
            {
                (await JoinAsync(running, _zoe)).ShouldBeSuccess();
            }
        }

        if (second == "Worker")
        {
            var overtaken = () => ExpireAsync(CommitFirstAsync);
            await overtaken.Should().ThrowAsync<ConcurrencyConflictException>();
            await ExpireAsync();
        }
        else
        {
            (await JoinAsync(running, _zoe, CommitFirstAsync)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
            (await JoinAsync(running, _zoe)).ShouldBeSuccess();
        }

        (await ReadAsync(next)).WaitingEntries.Should().BeEmpty();
        var requests = (await ReadAsync(running)).WaitingEntries.Where(entry => entry.Member == _zoe).ToArray();
        requests.Select(entry => entry.RequestedAt).Should().Equal(first == second ? [] : [_now]);
        requests.Should().NotContain(entry => entry.Id == asked);
        (await ReadRequestAsync(running)).Should().Be(requests.SingleOrDefault()?.Id.Value);
    }

    /// <summary>The questions of the worker translate to SQL Server, with the exact bounds they have in memory.</summary>
    [Fact]
    public async Task TheWorkerFinds_WhatIsDue_AndNothingItHasDone()
    {
        var (earlier, next) = await StoredAsync(seats: 1);
        var start = earlier.Session.FirstScheduledStart!.Value;
        await using var scope = database.OpenScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();

        async Task<bool> OpensAsync(DateTimeOffset now) => (await sessions.GetOpeningToWaitingMembersAsync(now)).Contains(next.Session.Id);
        async Task<bool> IsBehindAsync(DateTimeOffset now)
            => (await sessions.GetWithExpiredOffersAsync(now, 1000)).Any(session => session.Id == earlier.Session.Id);

        (await OpensAsync(Priorities.Start.AddTicks(-1))).Should().BeFalse();
        (await OpensAsync(Priorities.Start)).Should().BeTrue();
        (await OpensAsync(Priorities.Opening.AddHours(-24))).Should().BeTrue();
        (await OpensAsync(Priorities.Opening.AddHours(-24).AddTicks(1))).Should().BeFalse("nobody would have the time to answer");
        (await IsBehindAsync(start.AddTicks(-1))).Should().BeFalse();
        (await IsBehindAsync(start)).Should().BeTrue();

        await using (var settle = database.OpenScope())
        {
            var stored = (await settle.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(earlier.Session.Id))!;
            stored.ExpireOffers(start).ShouldBeSuccess();
            await settle.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        (await ReadAsync(earlier)).WaitingEntries.Should().HaveCount(2).And.OnlyContain(entry => entry.PriorityEndsAt == start.AddMonths(12));
        (await IsBehindAsync(start.AddMonths(12).AddTicks(-1))).Should().BeFalse();
        (await IsBehindAsync(start.AddMonths(12))).Should().BeTrue();
    }

    /// <summary>
    /// A session whose only class never got a new date is found by its former slot, twelve months later and not
    /// before, and no more once its requests are gone. Its answer reads a nullable instant and a set of classes, which
    /// SQL Server and SQLite may not compare alike.
    /// </summary>
    [Fact]
    public async Task TheWorkerFinds_ASessionNeverDatedAgain_AtTheEndOfItsPriority()
    {
        var undated = await Priorities.WaitedForAsync(_training, _zoe, _marc);
        var end = undated.Session.FirstScheduledStart!.Value.AddMonths(12);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(undated.Session, undated.Calendar,
            undated.Session.OnlyOccurrenceId(), Moments.Now.AddDays(1)).ShouldBeSuccess();
        await StoreAsync(undated);

        async Task<TrainingSession?> BehindAsync(IServiceProvider services, DateTimeOffset now)
            => (await services.GetRequiredService<ITrainingSessionRepository>().GetWithExpiredOffersAsync(now, 1000))
                .SingleOrDefault(session => session.Id == undated.Session.Id);

        await using var scope = database.OpenScope();
        (await BehindAsync(scope.ServiceProvider, end.AddTicks(-1))).Should().BeNull();
        var found = await BehindAsync(scope.ServiceProvider, end);
        found.Should().NotBeNull();
        found.ExpireOffers(end).ShouldBeSuccess();
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();

        (await ReadAsync(undated)).WaitingEntries.Should().BeEmpty();
        await using var again = database.OpenScope();
        (await BehindAsync(again.ServiceProvider, end)).Should().BeNull();
    }

    private async Task<(PlannedSession Earlier, PlannedSession Next)> StoredAsync(int seats, bool running = false)
    {
        var earlier = running
            ? Priorities.Full(_training, Priorities.Opening.AddDays(63))
            : await Priorities.WaitedForAsync(_training, _zoe, _marc);
        if (running)
        {
            await Priorities.JoinAsync(earlier, _zoe, Moments.Now);
            await Priorities.JoinAsync(earlier, _marc, Moments.Now.AddMinutes(1));
        }

        var next = Priorities.Next(_training, seats);
        await StoreAsync(earlier, next);
        return (earlier, next);
    }

    private async Task StoreAsync(params PlannedSession[] sessions)
    {
        await using var scope = database.OpenScope();
        var context = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        context.AddRange(sessions.Select(session => session.Session));
        context.AddRange(sessions.Select(session => session.Calendar));
        await context.SaveChangesAsync();
    }

    private async Task<TrainingSession> ReadAsync(PlannedSession session)
    {
        await using var scope = database.OpenScope();
        return (await scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(session.Session.Id))!;
    }

    // One pass of a host over one session, with whatever commits between its reads and its save.
    private async Task ServeAsync(PlannedSession session, Func<Task>? rival = null)
    {
        using var host = Compose();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await new WaitingPrioritySettlement(
            services.GetRequiredService<ITrainingSessionRepository>(), services.GetRequiredService<IEnrollmentRepository>(),
            new ParticipantVerifications(), new NoTrainer(),
            UnitOfWork(services, rival),
            new StoppedClock(_now)).SettleAsync(session.Session.Id);
    }

    private Task AcceptAsync(PlannedSession session, UserId member) => TakeASeatAsync(session, member, accept: true);

    private Task EnrollAsync(PlannedSession session, UserId member) => TakeASeatAsync(session, member, accept: false);

    private Task<Result> DeclineAsync(PlannedSession session, UserId member, Func<Task>? rival = null)
        => ChangeListAsync(session, member, leave: true, rival);

    private Task<Result> JoinAsync(PlannedSession session, UserId member, Func<Task>? rival = null)
        => ChangeListAsync(session, member, leave: false, rival);

    private async Task<Result> ChangeListAsync(PlannedSession session, UserId member, bool leave, Func<Task>? rival)
    {
        using var host = Compose();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var entry = leave ? (await ReadAsync(session)).WaitingEntries.Single(item => item.Member == member).Id.Value : (Guid?)null;
        return await EnrollmentChange.ChangeWaitingListAsync(services.GetRequiredService<ITrainingSessionRepository>(),
            services.GetRequiredService<IEnrollmentRepository>(), new ParticipantVerifications(), UnitOfWork(services, rival),
            new WaitingListRequest(session.Session.Id.Value, entry, member, null), _now);
    }

    // One change of a session, saved as a host saves it. A rival commits once the reactions have read the other sessions.
    private async Task ChangeAsync(PlannedSession session, Func<TrainingSession, Result> change, Func<Task>? rival = null)
    {
        using var host = Compose(rival);
        await using var scope = host.Services.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var stored = (await sessions.GetPublishedAsync(session.Session.Id))!;
        change(stored).ShouldBeSuccess();
        sessions.Update(stored);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private Task MakeRoomAsync(PlannedSession session, int seats)
        => ChangeAsync(session, stored =>
            TrainingSessionPlanningDomainService.ChangeDelivery(stored, session.Calendar, Deliveries.Onsite(seats), _now));

    private async Task<Guid?> ReadRequestAsync(PlannedSession session)
    {
        await using var scope = database.OpenScope();
        return (await scope.ServiceProvider.GetRequiredService<IWaitingEntryQuery>().GetAsync(session.Session.Id.Value, _zoe.Value, _now))?.Id;
    }

    private static ISchedulingUnitOfWork UnitOfWork(IServiceProvider services, Func<Task>? rival)
        => rival is null
            ? services.GetRequiredService<ISchedulingUnitOfWork>()
            : new OvertakenUnitOfWork(services.GetRequiredService<ISchedulingUnitOfWork>(), rival);

    private async Task TakeASeatAsync(PlannedSession session, UserId member, bool accept, Func<Task>? rival = null)
    {
        using var host = Compose();
        await using var scope = host.Services.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
        var stored = (await sessions.GetPublishedAsync(session.Session.Id))!;
        var offer = accept ? stored.WaitingEntries.Single(entry => entry.Member == member).Id : null;
        var enrollment = (await EnrollmentDomainService.EnrollAsync(stored, EnrollmentId.Generate(), member, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), _now, offerId: offer,
            reviewedOffer: offer is null ? null : LateOfferRevision.For(stored, offer, DeliveryChoice.Onsite))).ShouldBeSuccess();
        scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
        sessions.Update(stored);
        await UnitOfWork(scope.ServiceProvider, rival).SaveChangesAsync();
    }

    private async Task EraseAsync(UserId member)
    {
        using var host = Compose();
        await using var scope = host.Services.CreateAsyncScope();
        await ActivatorUtilities.CreateInstance<WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler>(scope.ServiceProvider)
            .HandleAsync(new AccountErasedIntegrationEvent(member.Value, "erased@example.com", "erased@example.com", null), CancellationToken.None);
    }

    private Microsoft.Extensions.Hosting.IHost Compose(Func<Task>? afterTheReactions = null) => database.Compose(services => services
        .AddSingleton(new Rival(afterTheReactions))
        .AddSingleton<TimeProvider>(new StoppedClock(_now))
        .AddScoped<EndWaitingPriorityWhenParticipantEnrolledDomainEventHandler>()
        .AddScoped<EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler>()
        .AddScoped<IDomainEventDispatcher, WaitingListDispatcher>());

    private sealed record Rival(Func<Task>? CommitAsync);

    // The two reactions that write the other sessions of the training.
    private sealed class WaitingListDispatcher(IServiceProvider services, Rival rival) : IDomainEventDispatcher
    {
        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            foreach (var enrolled in domainEvents.OfType<ParticipantEnrolledDomainEvent>())
            {
                await services.GetRequiredService<EndWaitingPriorityWhenParticipantEnrolledDomainEventHandler>().Handle(enrolled, cancellationToken);
            }

            foreach (var declined in domainEvents.OfType<SeatOfferDeclinedDomainEvent>())
            {
                await services.GetRequiredService<EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler>().Handle(declined, cancellationToken);
                await (rival.CommitAsync?.Invoke() ?? Task.CompletedTask);
            }
        }
    }

    private sealed class StoppedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class NoTrainer : ITrainerIdentityQuery
    {
        public Task<TrainerIdentityDto?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult<TrainerIdentityDto?>(null);
    }
}
