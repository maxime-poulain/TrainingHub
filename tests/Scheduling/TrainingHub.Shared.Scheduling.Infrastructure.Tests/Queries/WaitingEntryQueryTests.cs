using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// What a member on a waiting list reads of the days their request covers, through the real model.
/// </summary>
public sealed class WaitingEntryQueryTests
{
    /// <summary>The private offer and approval survive a reload. Only the audit survives acceptance.</summary>
    [Fact]
    public async Task LateInvitation_ExchangesPriorityForAPrivateOfferAndKeepsTheApproval()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var member = UserId.Generate();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        var close = session.EnrollmentPeriod!.ClosesAt;
        session.ReleaseSeat(DeliveryChoice.Onsite, [], close).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            await seed.SaveChangesAsync();
        }

        await using (var invite = store.OpenSession())
        {
            var stored = await invite.TrainingSessions.SingleAsync();
            stored.InviteAfterClose(null, DeliveryChoice.Onsite, close).ShouldBeSuccess();
            await invite.SaveChangesAsync();
        }

        await using (var accept = store.OpenSession())
        {
            var sessions = new TrainingSessionRepository(accept);
            (await sessions.GetWithExpiredOffersAsync(close, 10)).Should().BeEmpty();
            (await sessions.GetWithExpiredOffersAsync(close.AddHours(24), 10)).Should().ContainSingle();
            var query = new WaitingEntryQuery(accept);
            (await query.GetAsync(session.Id.Value, Guid.NewGuid(), close)).Should().BeNull();
            var invitation = await query.GetAsync(session.Id.Value, member.Value, close);
            invitation.Should().NotBeNull();
            invitation.LateInvitation.Should().BeTrue();
            invitation.Remote.Should().BeFalse();
            LateOfferRevision.TryFrom(invitation.OfferRevision, out var revision).Should().BeTrue();
            var stored = await accept.TrainingSessions.SingleAsync();
            var enrollment = (await EnrollmentDomainService.EnrollAsync(stored, EnrollmentId.Generate(), member,
                null, DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), close,
                offerId: WaitingEntryId.Create(invitation.Id), reviewedOffer: revision)).ShouldBeSuccess();
            accept.Enrollments.Add(enrollment);
            await accept.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        (await new WaitingEntryQuery(read).GetAsync(session.Id.Value, member.Value, close)).Should().BeNull();
        var audit = (await read.TrainingSessions.SingleAsync()).LateApprovals.Single();
        audit.EnrollmentId.Should().Be((await read.Enrollments.SingleAsync()).Id);
        audit.ApprovedBy.Should().Be(session.TrainerId);
        audit.ApprovedAt.Should().Be(close);
        audit.AcceptedAt.Should().Be(close);
    }

    /// <summary>
    /// A request covers every day of its session and names the one postponed without a new date as
    /// a former slot, so that the waiting list and the invitation word it as one (ENR-55, #310).
    /// </summary>
    [Fact]
    public async Task ADayAwaitingANewDate_IsReadAsAFormerSlot_BesideTheDayThatKeepsItsDate()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 1));
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        var member = UserId.Generate();
        (await EnrollmentDomainService.JoinWaitingListAsync(
            session, member, null, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[0].Id, Moments.Now).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainerCalendars.Add(calendar);
            seed.TrainingSessions.Add(session);
            await seed.SaveChangesAsync();
        }

        await using var context = store.OpenSession();
        var entry = await new WaitingEntryQuery(context).GetAsync(session.Id.Value, member.Value, Moments.Now);

        entry.Should().NotBeNull();
        entry.Occurrences.Select(day => (day.StartsAt, day.Postponed)).Should().Equal(
            (days[0].Schedule.StartsAt, true), (days[1].Schedule.StartsAt, false));
    }
}
