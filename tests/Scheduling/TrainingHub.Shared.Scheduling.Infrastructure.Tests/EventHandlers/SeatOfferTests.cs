using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.EventHandlers;

/// <summary>Exercise the precommit dispatcher with the actual EF change tracker.</summary>
public sealed class SeatOfferTests
{
    /// <summary>A member who lost verification no longer delays the next eligible member.</summary>
    [Fact]
    public async Task RecheckBeforeCommit_SkipsAnIneligibleMemberAndStagesOnlyTheSuccessor()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        var first = UserId.Generate();
        var second = UserId.Generate();
        foreach (var member in new[] { first, second })
        {
            (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
                new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        }

        await using (var setup = store.OpenSession())
        {
            new TrainingSessionRepository(setup).Add(session);
            await new SchedulingUnitOfWork(setup).SaveChangesAsync();
        }

        var verification = new Mock<IParticipantVerification>();
        verification.Setup(query => query.IsVerifiedAsync(second, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        var dispatcher = new OfferDispatcher();
        await using (var context = store.OpenSession(new DomainEventInterceptor(dispatcher)))
        {
            var sessions = new TrainingSessionRepository(context);
            dispatcher.Handler = new PublishIntegrationEventWhenSeatOfferedDomainEventHandler(
                sessions, Mock.Of<ITrainerIdentityQuery>(), verification.Object, new EnrollmentRepository(context), publisher.Object);
            var current = (await sessions.GetPublishedAsync(session.Id))!;
            TrainingSessionPlanningDomainService.ChangeDelivery(current, calendar, Deliveries.Hybrid(onsiteSeats: 3), Moments.Now).ShouldBeSuccess();
            sessions.Update(current);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var check = store.OpenSession();
        var saved = (await new TrainingSessionRepository(check).GetPublishedAsync(session.Id))!;
        var offered = saved.WaitingEntries.Should().ContainSingle().Which;
        offered.Member.Should().Be(second);
        offered.ExpiresAt.Should().Be(Moments.Now.AddHours(24));
        publisher.Verify(port => port.PublishAsync(
            new SeatOfferedIntegrationEvent(session.Id.Value, offered.Id.Value, second.Value), It.IsAny<CancellationToken>()), Times.Once);
        publisher.VerifyNoOtherCalls();
    }

    private sealed class OfferDispatcher : IDomainEventDispatcher
    {
        public PublishIntegrationEventWhenSeatOfferedDomainEventHandler Handler { get; set; } = null!;

        public async Task DispatchAsync(IReadOnlyCollection<IDomainEvent> domainEvents, CancellationToken cancellationToken = default)
        {
            foreach (var fact in domainEvents.OfType<SeatOfferedDomainEvent>())
            {
                await Handler.Handle(fact, cancellationToken);
            }
        }
    }
}
