using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Settlements;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Settlements;

/// <summary>
/// WAI-12 to WAI-14, WAI-16. The seats of a session about to open, offered to the members who waited by the worker that
/// settles closed enrollments (ADR 0213).
/// </summary>
public sealed class WaitingPrioritySettlementTests : IAsyncLifetime
{
    private static readonly TrainingId Training = TrainingId.Generate();
    private static readonly UserId Zoe = UserId.Generate();
    private static readonly UserId Marc = UserId.Generate();

    private readonly CapturedLog<EnrollmentSettlementWorker> _log = new();
    private readonly Mock<ITrainerIdentityQuery> _trainers = new();
    private readonly Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>> _publisher = new();
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A session is due from ten days to twenty-four hours before its opening, both included, while a request made
    /// elsewhere in its training is unused. The seat, the request it used and one fact are stored together.
    /// </summary>
    [Fact]
    public async Task ASessionThatOpensSoon_OffersItsSeatsOnce()
    {
        var earlier = await Priorities.WaitedForAsync(Training, Zoe);
        var next = Priorities.Next(Training);
        var otherTraining = Priorities.Next(TrainingId.Generate());
        await StoreAsync(earlier, next, otherTraining);

        (await DueAsync(Priorities.Start.AddTicks(-1))).Should().BeEmpty();
        (await DueAsync(Priorities.Opening.AddHours(-24).AddMilliseconds(1))).Should().BeEmpty("it would be found on every pass for nothing");
        (await DueAsync(Priorities.Opening.AddHours(-24))).Should().Equal(next.Session.Id);
        (await DueAsync(Priorities.Start)).Should().Equal(next.Session.Id);

        await ServeAsync(next, Priorities.Start);

        var offer = (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which;
        offer.Member.Should().Be(Zoe);
        offer.ExpiresAt.Should().Be(Priorities.Start.AddDays(7));
        offer.RequestedAt.Should().Be(Moments.Now);
        offer.PriorityEndsAt.Should().Be(earlier.Session.FirstScheduledStart!.Value.AddMonths(12));
        (await ReadAsync(next)).PriorityServedAt.Should().Be(Priorities.Start);
        (await ReadAsync(earlier)).WaitingEntries.Should().BeEmpty("that session was over, and the offer used the request");
        _publisher.Verify(port => port.PublishAsync(
            new SeatOfferedIntegrationEvent(next.Session.Id.Value, offer.Id.Value, Zoe.Value), It.IsAny<CancellationToken>()), Times.Once);
        (await DueAsync(Priorities.Start.AddMinutes(1))).Should().BeEmpty();
        await ServeAsync(next, Priorities.Start.AddMinutes(1));
        _publisher.VerifyNoOtherCalls();
    }

    /// <summary>
    /// The trainer of the session is recognized through the account they also have, and passed over. Nothing is saved
    /// when nobody else waits.
    /// </summary>
    [Fact]
    public async Task ItsOwnTrainer_IsPassedOver()
    {
        var earlier = await Priorities.WaitedForAsync(Training, Zoe);
        var next = Priorities.Next(Training);
        await StoreAsync(earlier, next);
        _trainers.Setup(query => query.GetByUserIdAsync(Zoe.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrainerIdentityDto(next.Session.TrainerId.Value, "Zoé", "Peeters"));

        await ServeAsync(next, Priorities.Start);

        (await ReadAsync(next)).WaitingEntries.Should().BeEmpty();
        (await ReadAsync(earlier)).WaitingEntries.Should().ContainSingle();
        (await DueAsync(Priorities.Start)).Should().ContainSingle("another session may still serve them, and so may this one");
    }

    /// <summary>
    /// A request kept by a session that began is written once, is not found again on every poll, and leaves the
    /// database at the exact end of its twelve months.
    /// </summary>
    [Fact]
    public async Task ARequestThatOutlivedItsSession_IsKeptOnceThenDeletedAtItsEnd()
    {
        var earlier = await Priorities.WaitedForAsync(Training, Zoe);
        await StoreAsync(earlier);
        var start = earlier.Session.FirstScheduledStart!.Value;
        var end = start.AddMonths(12);

        (await BehindAsync(start.AddTicks(-1))).Should().BeEmpty();
        (await BehindAsync(start)).Should().ContainSingle();
        await using (var context = _store.OpenSession())
        {
            var stored = (await new TrainingSessionRepository(context).GetWithExpiredOffersAsync(start, 10)).Single();
            stored.ExpireOffers(start).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadAsync(earlier)).WaitingEntries.Should().ContainSingle().Which.PriorityEndsAt.Should().Be(end);
        (await BehindAsync(start.AddDays(1))).Should().BeEmpty("a full batch of kept requests would hold up the others");
        (await BehindAsync(end.AddTicks(-1))).Should().BeEmpty();

        await RunWorkerAsync(end);

        (await ReadAsync(earlier)).WaitingEntries.Should().BeEmpty();
    }

    /// <summary>
    /// WAI-14. A session whose only class was postponed and never got a new date never begins. The worker finds it once
    /// the twelve months counted from the former slot have passed, deletes its requests, and finds it no more. A class
    /// that still has a date to come keeps the requests, however old the former slot beside it.
    /// </summary>
    [Fact]
    public async Task ARequestOfASessionNeverDatedAgain_IsDeletedTwelveMonthsAfterTheFormerSlot()
    {
        var undated = await Priorities.WaitedForAsync(Training, Zoe);
        var end = undated.Session.FirstScheduledStart!.Value.AddMonths(12);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(undated.Session, undated.Calendar,
            undated.Session.OnlyOccurrenceId(), Moments.Now.AddDays(1)).ShouldBeSuccess();
        var (moved, _) = await FirstClassPostponedAsync(secondMovedTo: Moments.ScheduleIn(500));
        await StoreAsync(undated, moved);

        (await BehindAsync(end.AddTicks(-1))).Should().BeEmpty();
        (await BehindAsync(end)).Should().ContainSingle().Which.Id.Should().Be(undated.Session.Id);

        await RunWorkerAsync(end);

        var stored = await ReadAsync(undated);
        stored.Status.Should().Be(TrainingSessionStatus.Published);
        stored.WaitingEntries.Should().BeEmpty();
        (await ReadAsync(moved)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
        (await BehindAsync(end)).Should().BeEmpty("a session found on every poll would hold up the others");
    }

    /// <summary>
    /// WAI-14. Once no class of a session has a date, the first former slot counts for a request whose end was not
    /// recorded. One recorded before that, when the session closed to newcomers, stands.
    /// </summary>
    /// <param name="recorded">Whether the end was recorded while the second class still had its date.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARequestOfASessionWithoutAnyDateLeft_IsFoundAtTheFirstFormerSlotOrAtItsRecordedEnd(bool recorded)
    {
        var (session, classes) = await FirstClassPostponedAsync();
        if (recorded)
        {
            TrainingSessionPlanningDomainService.WithdrawTraining(session.Session, session.Calendar, TrainingWithdrawal.Final, Moments.Now.AddDays(1))
                .ShouldBeSuccess();
        }

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session.Session, session.Calendar, classes[1].Id, Moments.Now.AddDays(2)).ShouldBeSuccess();
        await StoreAsync(session);
        var end = classes[recorded ? 1 : 0].Schedule.StartsAt.AddMonths(12);

        (await BehindAsync(end.AddTicks(-1))).Should().BeEmpty();
        (await BehindAsync(end)).Should().ContainSingle();
    }

    /// <summary>
    /// ENR-61. A late invitation is not a request to delete. Once no class has a date left, more than twelve months
    /// after the first former slot, its session is found at the end of the invitation alone and once.
    /// </summary>
    [Fact]
    public async Task ALateInvitationOfASessionWithoutAnyDateLeft_IsFoundOnceAtItsOwnDeadline()
    {
        var (session, classes) = await FirstClassPostponedAsync(secondMovedTo: Moments.ScheduleIn(500));
        session.Session.LeaveWaitingList(Marc, session.Session.WaitingEntries.Single().Id, Moments.Now.AddDays(1)).ShouldBeSuccess();
        var invited = Moments.Now.AddDays(495);
        session.Session.InviteAfterClose(Zoe, DeliveryChoice.Remote, invited).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session.Session, session.Calendar, classes[1].Id, invited.AddHours(1)).ShouldBeSuccess();
        await StoreAsync(session);
        var deadline = session.Session.WaitingEntries.Single().ExpiresAt!.Value;

        (await BehindAsync(invited.AddHours(2))).Should().BeEmpty("nothing would change, on this pass or the next ones");
        (await BehindAsync(deadline)).Should().ContainSingle();

        await RunWorkerAsync(deadline);

        (await ReadAsync(session)).WaitingEntries.Should().BeEmpty();
        (await BehindAsync(deadline)).Should().BeEmpty();
    }

    /// <summary>
    /// AC-WAI-08, WAI-16. One pass of the worker ends the seat nobody answered for and offers it to the next member, who
    /// has until the opening, however late that pass is. The same save ends the member's place in a list still running.
    /// What they asked after the deadline is new, and stays.
    /// </summary>
    [Fact]
    public async Task OnePassOfTheWorker_GivesAnUnansweredSeatToTheNextMember()
    {
        var earlier = await Priorities.WaitedForAsync(Training, Zoe, Marc);
        var running = Priorities.Full(Training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, Zoe, Moments.Now.AddDays(1));
        var next = Priorities.Next(Training, seats: 1);
        await StoreAsync(earlier, running, next);
        await RunWorkerAsync(Priorities.Start);
        (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
        (await ReadAsync(running)).WaitingEntries.Should().ContainSingle();
        var asked = Priorities.Full(Training, Priorities.Opening.AddDays(70));
        await Priorities.JoinAsync(asked, Zoe, Priorities.Start.AddDays(7));
        await StoreAsync(asked);

        await RunWorkerAsync(Priorities.Start.AddDays(7).AddHours(1));

        (await ReadAsync(running)).WaitingEntries.Should().BeEmpty();
        (await ReadAsync(asked)).WaitingEntries.Should().ContainSingle();

        var offer = (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which;
        offer.Member.Should().Be(Marc);
        offer.ExpiresAt.Should().Be(Priorities.Opening);

        await RunWorkerAsync(Priorities.Opening);

        (await ReadAsync(next)).WaitingEntries.Should().BeEmpty("every seat is open to everybody");
        _log.Lines.Should().BeEmpty();
    }

    /// <summary>
    /// WAI-14. A seat taken in another session of the training releases the one held here, in the same save and
    /// without a message, and the next member gets it.
    /// </summary>
    [Fact]
    public async Task ASeatTakenElsewhere_ReleasesTheOneHeldHere()
    {
        var earlier = await Priorities.WaitedForAsync(Training, Zoe, Marc);
        var next = Priorities.Next(Training, seats: 1);
        var open = Sessions.ReadyDraft(Deliveries.Hybrid(), Training, Moments.ScheduleIn(80));
        open.Session.ChangeEnrollmentPeriod(EnrollmentPeriod.Create(Moments.Now, Priorities.Opening.AddDays(5)).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
        open.Session.PublishOnOffer(open.Calendar, Moments.Now).ShouldBeSuccess();
        await StoreAsync(earlier, next, open);
        await ServeAsync(next, Priorities.Start);
        _publisher.Invocations.Clear();

        await using (var services = Services(Priorities.Start))
        await using (var scope = services.CreateAsyncScope())
        {
            var sessions = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
            var session = (await sessions.GetPublishedAsync(open.Session.Id))!;
            var enrollment = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), Zoe, null, DeliveryChoice.Remote,
                new ParticipantVerifications(), new EnrollmentQuestions(), Priorities.Start)).ShouldBeSuccess();
            scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
            sessions.Update(session);
            await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        (await ReadAsync(next)).WaitingEntries.Should().BeEmpty();
        _publisher.VerifyNoOtherCalls();
        await ServeAsync(next, Priorities.Start.AddMinutes(1));
        var offer = (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which;
        (offer.Member, offer.ExpiresAt).Should().Be((Marc, Priorities.Opening));
    }

    /// <summary>
    /// AC-WAI-12. Zoé declines the ordinary seat a full session offers them. The next member there is offered it at once,
    /// and nothing is left of what Zoé asked elsewhere, the place in a list still running included. The seat held before
    /// an opening stays theirs to answer for. If its session is then canceled, no request comes back.
    /// </summary>
    [Fact]
    public async Task ADeclinedSeat_EndsEveryOtherRequestOfItsMember_InTheSameSave()
    {
        var paul = UserId.Generate();
        var earlier = await Priorities.WaitedForAsync(Training, Zoe, Marc);
        var running = Priorities.Full(Training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, Zoe, Moments.Now.AddDays(1));
        var offering = Priorities.Full(Training, Priorities.Opening.AddDays(70));
        await Priorities.JoinAsync(offering, Zoe, Moments.Now.AddDays(1));
        await Priorities.JoinAsync(offering, paul, Moments.Now.AddDays(2));
        var next = Priorities.Next(Training, seats: 1);
        await Priorities.ServeAsync(next, Priorities.Start, earlier, running, offering);
        TrainingSessionPlanningDomainService.ChangeDelivery(
            offering.Session, offering.Calendar, Deliveries.Onsite(3), Priorities.Start).ShouldBeSuccess();
        await StoreAsync(earlier, running, offering, next);
        (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
        var now = Priorities.Start.AddDays(1);

        await using (var services = Services(now))
        await using (var scope = services.CreateAsyncScope())
        {
            (await EnrollmentChange.ChangeWaitingListAsync(
                scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>(),
                scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>(),
                new ParticipantVerifications(), scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>(),
                new WaitingListRequest(offering.Session.Id.Value,
                    offering.Session.WaitingEntries.Single(entry => entry.Member == Zoe).Id.Value, Zoe, null), now)).ShouldBeSuccess();
        }

        (await ReadAsync(running)).WaitingEntries.Should().BeEmpty();
        var held = (await ReadAsync(next)).WaitingEntries.Should().ContainSingle().Which;
        (held.Member, held.ExpiresAt, held.RequestedAt).Should().Be((Zoe, Priorities.Start.AddDays(7), null));
        var offered = (await ReadAsync(offering)).WaitingEntries.Should().ContainSingle().Which;
        (offered.Member, offered.ExpiresAt).Should().Be((paul, now.AddDays(3)));
    }

    /// <summary>
    /// WAI-16. A seat that would go to somebody who may no longer enroll there is passed on without a message. They
    /// declined nothing, so what they asked elsewhere stays.
    /// </summary>
    [Fact]
    public async Task ASeatForSomebodyWhoMayNoLongerEnroll_CostsThemNothingElsewhere()
    {
        var running = Priorities.Full(Training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, Zoe, Moments.Now);
        await Priorities.JoinAsync(running, Marc, Moments.Now);
        var other = await Priorities.WaitedForAsync(Training, Zoe);
        await StoreAsync(running, other);

        var now = Moments.Now.AddHours(1);
        await using (var services = Services(now, unverified: Zoe))
        await using (var scope = services.CreateAsyncScope())
        {
            var sessions = scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>();
            var session = (await sessions.GetPublishedAsync(running.Session.Id))!;
            session.ReleaseSeat(DeliveryChoice.Onsite, [], now).ShouldBeSuccess();
            sessions.Update(session);
            await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        (await ReadAsync(running)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
        (await ReadAsync(other)).WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
        _publisher.Verify(port => port.PublishAsync(It.IsAny<SeatOfferedIntegrationEvent>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>An erased account keeps neither the seat held for it nor a request in a session that is over.</summary>
    [Fact]
    public async Task AnErasedAccount_LeavesNoSeatHeldAndNoRequest()
    {
        var earlier = await Priorities.WaitedForAsync(Training, Zoe, Marc);
        var next = Priorities.Next(Training, seats: 1);
        await StoreAsync(earlier, next);
        await RunWorkerAsync(Priorities.Start);

        await using (var services = Services(Priorities.Start))
        {
            foreach (var member in new[] { Zoe, Marc })
            {
                await using var scope = services.CreateAsyncScope();
                await ActivatorUtilities.CreateInstance<WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler>(scope.ServiceProvider)
                    .HandleAsync(new AccountErasedIntegrationEvent(member.Value, "erased@example.com", "erased@example.com", null), CancellationToken.None);
            }
        }

        (await ReadAsync(next)).WaitingEntries.Should().BeEmpty();
        (await ReadAsync(earlier)).WaitingEntries.Should().BeEmpty();
        (await DueAsync(Priorities.Start)).Should().BeEmpty();
    }

    /// <summary>
    /// A draft, a session kept for its participants and requests already used are never due.
    /// </summary>
    [Fact]
    public async Task ASessionThatServesNobody_IsNotDue()
    {
        var running = Priorities.Full(Training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, Zoe, Moments.Now);
        var draft = Priorities.Next(Training);
        draft.Session.Unpublish(Moments.Now).ShouldBeSuccess();
        var kept = Priorities.Next(Training);
        await Priorities.ServeAsync(kept, Priorities.Start, await Priorities.WaitedForAsync(Training, Marc));
        var offer = kept.Session.WaitingEntries.Single().Id;
        (await EnrollmentDomainService.EnrollAsync(kept.Session, EnrollmentId.Generate(), Marc, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Priorities.Start, offerId: offer,
            reviewedOffer: LateOfferRevision.For(kept.Session, offer, DeliveryChoice.Onsite))).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.WithdrawTraining(kept.Session, kept.Calendar, TrainingWithdrawal.Final, Priorities.Start).ShouldBeSuccess();
        await StoreAsync(running, draft, kept);
        (await DueAsync(Priorities.Start)).Should().BeEmpty();
        var next = Priorities.Next(Training);
        await StoreAsync(next);
        (await DueAsync(Priorities.Start)).Should().Equal(next.Session.Id);

        await ServeAsync(next, Priorities.Start);

        (await ReadAsync(running)).WaitingEntries.Should().ContainSingle("their place in that list stays").Which.PrioritySpent.Should().BeTrue();
        (await DueAsync(Priorities.Start)).Should().BeEmpty();
    }

    // A full session over two days where Marc waits, whose first class has no date any more.
    private static async Task<(PlannedSession Session, TrainingOccurrence[] Classes)> FirstClassPostponedAsync(OccurrenceSchedule? secondMovedTo = null)
    {
        var planned = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(2));
        planned.Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        planned.Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        await Priorities.JoinAsync(planned, Marc, Moments.Now);
        var classes = planned.Session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(planned.Session, planned.Calendar, classes[0].Id, Moments.Now.AddDays(1)).ShouldBeSuccess();
        if (secondMovedTo is not null)
        {
            TrainingSessionPlanningDomainService.RescheduleOccurrence(planned.Session, planned.Calendar, classes[1].Id, secondMovedTo,
                RescheduleReason.Planned, Cancellations.Trainer, Moments.Now.AddDays(1)).ShouldBeSuccess();
        }

        return (planned, classes);
    }

    private async Task StoreAsync(params PlannedSession[] sessions)
    {
        await using var context = _store.OpenSession();
        foreach (var (session, calendar) in sessions)
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<TrainingSession> ReadAsync(PlannedSession session)
    {
        await using var context = _store.OpenSession();
        return (await new TrainingSessionRepository(context).GetByIdAsync(session.Session.Id))!;
    }

    private async Task<IReadOnlyList<TrainingSession>> BehindAsync(DateTimeOffset now)
    {
        await using var context = _store.OpenSession();
        return await new TrainingSessionRepository(context).GetWithExpiredOffersAsync(now, 10);
    }

    private async Task<IReadOnlyList<TrainingSessionId>> DueAsync(DateTimeOffset now)
    {
        await using var services = Services(now);
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<WaitingPrioritySettlement>().FindDueAsync();
    }

    private async Task ServeAsync(PlannedSession session, DateTimeOffset now)
    {
        await using var services = Services(now);
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WaitingPrioritySettlement>().SettleAsync(session.Session.Id);
    }

    // The second pass asks for its first settlement once the first pass has served everybody.
    private async Task RunWorkerAsync(DateTimeOffset now)
    {
        var secondPass = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = 0;
        await using var services = Services(now, () =>
        {
            if (Interlocked.Increment(ref asked) == 2)
            {
                secondPass.SetResult();
            }
        });
        using var worker = new EnrollmentSettlementWorker(services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new EnrollmentSettlementOptions { PollInterval = TimeSpan.FromMilliseconds(10) }), TimeProvider.System, _log);

        await worker.StartAsync(CancellationToken.None);
        await secondPass.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(CancellationToken.None);
    }

    private ServiceProvider Services(DateTimeOffset now, Action? passBegins = null, UserId? unverified = null)
        => new ServiceCollection()
            .AddSingleton<TimeProvider>(new ManualClock(now))
            .AddScoped<IDomainEventDispatcher, PriorityDispatcher>()
            .AddScoped(provider => _store.OpenSession(new DomainEventInterceptor(new DeferredDispatcher(provider))))
            .AddScoped<ITrainingSessionRepository, TrainingSessionRepository>()
            .AddScoped<ITrainerCalendarRepository, TrainerCalendarRepository>()
            .AddScoped<IEnrollmentRepository, EnrollmentRepository>()
            .AddScoped<IMakeUpRepository, MakeUpRepository>()
            .AddScoped<ISchedulingUnitOfWork, SchedulingUnitOfWork>()
            .AddSingleton<IParticipantVerification>(new ParticipantVerifications(unproved: unverified))
            .AddSingleton(_trainers.Object)
            .AddSingleton(_publisher.Object)
            .AddScoped<PublishIntegrationEventWhenSeatOfferedDomainEventHandler>()
            .AddScoped<EndWaitingPriorityWhenParticipantEnrolledDomainEventHandler>()
            .AddScoped<EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler>()
            .AddScoped(provider =>
            {
                passBegins?.Invoke();
                return ActivatorUtilities.CreateInstance<MakeUpSettlement>(provider);
            })
            .AddScoped<EnrollmentSettlement>()
            .AddScoped<WaitingPrioritySettlement>()
            .BuildServiceProvider(validateScopes: true);

    // The three reactions a host runs before the save, through the context that is saving.
    private sealed class PriorityDispatcher(IServiceProvider services) : IDomainEventDispatcher
    {
        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            foreach (var fact in domainEvents)
            {
                await (fact switch
                {
                    SeatOfferedDomainEvent offered => services
                        .GetRequiredService<PublishIntegrationEventWhenSeatOfferedDomainEventHandler>().Handle(offered, cancellationToken),
                    SeatOfferDeclinedDomainEvent declined => services
                        .GetRequiredService<EndWaitingRequestsWhenSeatOfferDeclinedDomainEventHandler>().Handle(declined, cancellationToken),
                    ParticipantEnrolledDomainEvent enrolled => services
                        .GetRequiredService<EndWaitingPriorityWhenParticipantEnrolledDomainEventHandler>().Handle(enrolled, cancellationToken),
                    _ => ValueTask.CompletedTask
                });
            }
        }
    }

    // The handlers need the context, and the context needs its interceptor first.
    private sealed class DeferredDispatcher(IServiceProvider services) : IDomainEventDispatcher
    {
        public Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
            => services.GetRequiredService<IDomainEventDispatcher>().DispatchAsync(domainEvents, cancellationToken);
    }
}
