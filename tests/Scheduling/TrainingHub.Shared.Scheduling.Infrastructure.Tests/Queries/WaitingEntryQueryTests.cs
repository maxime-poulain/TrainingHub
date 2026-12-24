using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain;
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
            (await query.GetAsync(session.Id.Value, member.Value, close.AddHours(24))).Should().BeNull("the late offer has expired");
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
    /// Closing ends the offer, not the request: both members still read theirs without a deadline. From the first
    /// class on it only gives a priority in another session, whose end they read, until that end (WAI-03, WAI-07, WAI-14).
    /// </summary>
    [Fact]
    public async Task ARequestKeptAtTheClose_CanBeReadAndLeftUntilItsPriorityEnds()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var offered = UserId.Generate();
        var waiting = UserId.Generate();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        foreach (var member in new[] { offered, waiting })
        {
            (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
                new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        }

        var close = session.EnrollmentPeriod!.ClosesAt;
        var start = session.FirstScheduledStart!.Value;
        session.ReleaseSeat(DeliveryChoice.Onsite, [], close.AddHours(-1)).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new WaitingEntryQuery(read);
        var before = await query.GetWaitingListAsync(session.Id.Value, offered.Value, close.AddTicks(-1));
        before.NoRequestBecause.Should().BeNull();
        before.Entry!.ExpiresAt.Should().Be(close);

        foreach (var member in new[] { offered, waiting })
        {
            foreach (var now in new[] { close, start.AddTicks(-1) })
            {
                var after = await query.GetWaitingListAsync(session.Id.Value, member.Value, now);
                after.NoRequestBecause!.ErrorCode.Should().Be(TrainingSessionErrorCodes.EnrollmentClosed);
                after.Entry.Should().NotBeNull();
                after.Entry.Id.Should().Be(session.WaitingEntries.Single(entry => entry.Member == member).Id.Value);
                after.Entry.ExpiresAt.Should().BeNull("the ordinary offer ended with enrollment");
                after.Entry.LateInvitation.Should().BeFalse();
                after.Entry.PriorityUntil.Should().BeNull();
            }

            var over = await query.GetWaitingListAsync(session.Id.Value, member.Value, start);
            over.Entry!.PriorityUntil.Should().Be(start.AddMonths(12));
            over.Entry.ExpiresAt.Should().BeNull();
            (await query.GetAsync(session.Id.Value, member.Value, start.AddMonths(12).AddTicks(-1))).Should().NotBeNull();
            (await query.GetAsync(session.Id.Value, member.Value, start.AddMonths(12))).Should().BeNull();
        }

        await using (var leave = store.OpenSession())
        {
            var stored = await leave.TrainingSessions.SingleAsync();
            var kept = await query.GetAsync(session.Id.Value, offered.Value, close);
            stored.LeaveWaitingList(offered, WaitingEntryId.Create(kept!.Id), close).ShouldBeSuccess();
            await leave.SaveChangesAsync();
        }

        (await query.GetWaitingListAsync(session.Id.Value, offered.Value, close)).Entry.Should().BeNull();
        (await query.GetAsync(session.Id.Value, waiting.Value, close)).Should().NotBeNull();
    }

    /// <summary>
    /// A seat to answer for is read before an older request, an ordinary offer included: it has a deadline.
    /// </summary>
    [Fact]
    public async Task ASeatOfferedInARunningList_IsReadBeforeAnOlderRequest()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (training, member) = (TrainingId.Generate(), UserId.Generate());
        var earlier = await Priorities.WaitedForAsync(training, member);
        var running = Priorities.Full(training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, member, Moments.Now.AddDays(1));
        var offered = Moments.Now.AddDays(2);
        TrainingSessionPlanningDomainService.ChangeDelivery(running.Session, running.Calendar, Deliveries.Onsite(3), offered).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.AddRange(earlier.Session, running.Session);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        (await new WaitingEntryQuery(read).GetPriorityAsync(training.Value, member.Value, offered)).Should().Be(new WaitingPriorityDto(
            running.Session.Id.Value, running.Session.WaitingEntries.Single().Id.Value, offered.AddDays(3), null));
    }

    /// <summary>
    /// WAI-14. A request made to a session whose only class never got a new date ends twelve months after the former
    /// slot, whether or not the worker deleted it.
    /// </summary>
    [Fact]
    public async Task ARequestOfASessionNeverDatedAgain_IsReadUntilItsPriorityEnds()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var training = TrainingId.Generate();
        var member = UserId.Generate();
        var (session, calendar) = await Priorities.WaitedForAsync(training, member);
        var end = session.FirstScheduledStart!.Value.AddMonths(12);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, session.OnlyOccurrenceId(), Moments.Now.AddDays(1)).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new WaitingEntryQuery(read);
        (await query.GetAsync(session.Id.Value, member.Value, end.AddTicks(-1))).Should().NotBeNull();
        (await query.GetPriorityAsync(training.Value, member.Value, end.AddTicks(-1))).Should().NotBeNull();
        (await query.GetAsync(session.Id.Value, member.Value, end)).Should().BeNull();
        (await query.GetPriorityAsync(training.Value, member.Value, end)).Should().BeNull();
    }

    /// <summary>
    /// WAI-09. Whoever has no request reads why none can be made: enrollment has not opened, or is over, the session's
    /// cancellation and its closure to newcomers included. A draft reads as a session that does not exist.
    /// </summary>
    [Fact]
    public async Task ASessionThatTakesNoRequest_NamesWhy_AndADraftNamesNothing()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (offered, canceled, kept, draft) = (Priorities.Next(TrainingId.Generate()), Priorities.Next(TrainingId.Generate()),
            Priorities.Full(TrainingId.Generate(), Priorities.Opening.AddDays(35)), Priorities.Next(TrainingId.Generate()));
        TrainingSessionPlanningDomainService.Cancel(canceled.Session, canceled.Calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.WithdrawTraining(kept.Session, kept.Calendar, TrainingWithdrawal.Final, Moments.Now).ShouldBeSuccess();
        draft.Session.Unpublish(Moments.Now).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.AddRange(offered.Session, canceled.Session, kept.Session, draft.Session);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new WaitingEntryQuery(read);
        async Task<ErrorCode?> ReasonAsync(Guid session, DateTimeOffset now)
        {
            var list = await query.GetWaitingListAsync(session, Guid.NewGuid(), now);
            list.Entry.Should().BeNull();
            return list.NoRequestBecause?.ErrorCode;
        }

        var closes = offered.Session.EnrollmentPeriod!.ClosesAt;
        (await ReasonAsync(offered.Session.Id.Value, Priorities.Opening.AddTicks(-1))).Should().Be(TrainingSessionErrorCodes.EnrollmentNotOpen);
        (await ReasonAsync(offered.Session.Id.Value, Priorities.Opening)).Should().BeNull();
        (await ReasonAsync(offered.Session.Id.Value, closes.AddTicks(-1))).Should().BeNull();
        (await ReasonAsync(offered.Session.Id.Value, closes)).Should().Be(TrainingSessionErrorCodes.EnrollmentClosed);
        (await ReasonAsync(canceled.Session.Id.Value, Moments.Now)).Should().Be(TrainingSessionErrorCodes.EnrollmentClosed);
        (await ReasonAsync(kept.Session.Id.Value, Moments.Now)).Should().Be(TrainingSessionErrorCodes.EnrollmentClosed);
        (await ReasonAsync(draft.Session.Id.Value, Moments.Now)).Should().BeNull();
        (await ReasonAsync(Guid.NewGuid(), Moments.Now)).Should().BeNull();
    }

    /// <summary>
    /// WAI-13, WAI-16. A seat held before the opening reads both its deadline and the opening, and ends at that deadline
    /// whether or not the worker ran. Until then the member's place in a list still running stays, and gives nothing
    /// elsewhere. Their silence ends it with the rest.
    /// </summary>
    [Fact]
    public async Task ASeatHeldBeforeTheOpening_IsThePriorityReadFirst_UntilItsDeadline()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var training = TrainingId.Generate();
        var member = UserId.Generate();
        var earlier = await Priorities.WaitedForAsync(training, member);
        var running = Priorities.Full(training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, member, Moments.Now.AddDays(1));
        var next = Priorities.Next(training);
        TrainingSessionPlanningDomainService.ChangeVenue(next.Session, next.Calendar, next.Session.OnlyOccurrenceId(),
            Deliveries.Elsewhere(), Deliveries.BurstPipe(), Cancellations.Trainer, Moments.Now).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.AddRange(earlier.Session, running.Session, next.Session);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new WaitingEntryQuery(read);
        var ends = earlier.Session.FirstScheduledStart!.Value.AddMonths(12);
        var asked = earlier.Session.WaitingEntries.Single().Id.Value;
        (await query.GetPriorityAsync(training.Value, member.Value, Moments.Now.AddDays(2)))
            .Should().Be(new WaitingPriorityDto(earlier.Session.Id.Value, asked, null, null), "the older request ranks them");
        (await query.GetPriorityAsync(training.Value, member.Value, Priorities.Start))
            .Should().Be(new WaitingPriorityDto(earlier.Session.Id.Value, asked, null, ends));
        (await query.GetPriorityAsync(training.Value, member.Value, ends))
            .Should().BeEquivalentTo(new { TrainingSessionId = running.Session.Id.Value }, "the later request has its own twelve months");
        (await query.GetPriorityAsync(training.Value, Guid.NewGuid(), Priorities.Start)).Should().BeNull();
        (await query.GetPriorityAsync(Guid.NewGuid(), member.Value, Priorities.Start)).Should().BeNull();

        await using (var serve = store.OpenSession())
        {
            var stored = await serve.TrainingSessions.ToListAsync();
            (await EnrollmentDomainService.OfferPrioritySeatsAsync(stored.Single(session => session.Id == next.Session.Id),
                [.. stored.Where(session => session.Id != next.Session.Id)], new ParticipantVerifications(), new EnrollmentQuestions(),
                (_, _) => Task.FromResult<TrainerId?>(null), Priorities.Start)).ShouldBeSuccess();
            await serve.SaveChangesAsync();
        }

        var deadline = Priorities.Start.AddDays(7);
        var offer = await query.GetAsync(next.Session.Id.Value, member.Value, deadline.AddTicks(-1));
        offer!.ExpiresAt.Should().Be(deadline);
        offer.OpensToEverybodyAt.Should().Be(Priorities.Opening);
        offer.PriorityUntil.Should().BeNull();
        offer.LateInvitation.Should().BeFalse();
        offer.Occurrences.Should().ContainSingle().Which.Should().BeEquivalentTo(new { MovedToVenue = "Annex", MovedToCity = "Brussels" });
        LateOfferRevision.TryFrom(offer.OfferRevision, out var shown).Should().BeTrue();
        shown.Should().Be(LateOfferRevision.For(
            await read.TrainingSessions.AsNoTracking().SingleAsync(session => session.Id == next.Session.Id),
            WaitingEntryId.Create(offer.Id), DeliveryChoice.Onsite), "the terms shown are the terms accepted");
        (await query.GetPriorityAsync(training.Value, member.Value, Priorities.Start))
            .Should().Be(new WaitingPriorityDto(next.Session.Id.Value, offer.Id, deadline, null));
        (await query.GetAsync(next.Session.Id.Value, member.Value, deadline)).Should().BeNull();
        (await query.GetPriorityAsync(training.Value, member.Value, deadline)).Should().BeNull("their silence ended every request");
        (await query.GetAsync(running.Session.Id.Value, member.Value, deadline.AddTicks(-1))).Should().NotBeNull();
        (await query.GetAsync(running.Session.Id.Value, member.Value, deadline)).Should().BeNull();
    }

    /// <summary>
    /// WAI-16. Before the worker's next pass, a member who let a seat go reads none of the requests they had made by its
    /// deadline, and the one they made since. An offer that ended without them, and a remote invitation, cost nothing.
    /// </summary>
    /// <param name="offer">What ended without an answer.</param>
    /// <param name="kept">Whether the request made elsewhere before that is still read.</param>
    [Theory]
    [InlineData("Unanswered", false)]
    [InlineData("CutShortByTheClose", true)]
    [InlineData("Remote", true)]
    [InlineData("BegunBeforeTheDeadline", true)]
    public async Task ARequestMadeElsewhere_AfterAnOfferEndedWithoutAnAnswer_IsReadUnlessItsMemberWasSilent(string offer, bool kept)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (training, member) = (TrainingId.Generate(), UserId.Generate());
        var elsewhere = Priorities.Full(training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(elsewhere, member, Moments.Now);
        var start = Moments.ScheduleIn(30).StartsAt;
        var close = start.AddDays(-5);
        var (session, calendar) = Priorities.Full(training, start, Deliveries.Hybrid(2), close);
        await Priorities.JoinAsync(new PlannedSession(session, calendar), member, Moments.Now.AddHours(1));
        var offeredAt = offer switch
        {
            "Unanswered" => Moments.Now.AddDays(1),
            "CutShortByTheClose" => close.AddDays(-1),
            _ => close.AddMinutes(1)
        };
        if (offer == "Remote")
        {
            session.LeaveWaitingList(member, session.WaitingEntries.Single().Id, offeredAt).ShouldBeSuccess();
            session.InviteAfterClose(member, DeliveryChoice.Remote, offeredAt).ShouldBeSuccess();
        }
        else
        {
            TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(3), offeredAt).ShouldBeSuccess();
        }

        if (offer == "BegunBeforeTheDeadline")
        {
            session.InviteAfterClose(null, DeliveryChoice.Onsite, offeredAt).ShouldBeSuccess();
            var begins = offeredAt.AddHours(23);
            TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, session.OnlyOccurrenceId(),
                OccurrenceSchedule.Create(begins, begins.AddHours(3)).ShouldBeSuccess(), RescheduleReason.Unforeseen, Cancellations.Trainer,
                offeredAt).ShouldBeSuccess();
        }

        var deadline = session.WaitingEntries.Single().ExpiresAt!.Value;
        var offering = Priorities.Full(training, Priorities.Opening.AddDays(77));
        await Priorities.JoinAsync(offering, member, Moments.Now.AddHours(2));
        TrainingSessionPlanningDomainService.ChangeDelivery(offering.Session, offering.Calendar, Deliveries.Onsite(3), deadline.AddDays(-1)).ShouldBeSuccess();
        var since = Priorities.Full(training, Priorities.Opening.AddDays(70));
        await Priorities.JoinAsync(since, member, deadline);
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.AddRange(elsewhere.Session, session, offering.Session, since.Session);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new WaitingEntryQuery(read);
        (await query.GetAsync(elsewhere.Session.Id.Value, member.Value, deadline.AddTicks(-1))).Should().NotBeNull("they can still answer");
        (await query.GetAsync(elsewhere.Session.Id.Value, member.Value, deadline) is not null).Should().Be(kept);
        (await query.GetAsync(since.Session.Id.Value, member.Value, deadline)).Should().NotBeNull();
        (await query.GetAsync(session.Id.Value, member.Value, deadline) is { ExpiresAt: null })
            .Should().Be(offer is "CutShortByTheClose" or "BegunBeforeTheDeadline", "their request there keeps its priority, not its deadline");
        (await query.GetAsync(offering.Session.Id.Value, member.Value, deadline))!.ExpiresAt
            .Should().Be(deadline.AddDays(2), "a seat offered in another session waits for its own answer");
        (await query.GetPriorityAsync(training.Value, member.Value, deadline))!.TrainingSessionId.Should().Be(offering.Session.Id.Value);
    }

    /// <summary>A silence costs the requests made for its own training. What the member asked in another one is still read.</summary>
    [Fact]
    public async Task ASilenceInAnotherTraining_HidesNoRequest()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (training, member) = (TrainingId.Generate(), UserId.Generate());
        var waitedFor = Priorities.Full(training, Priorities.Opening.AddDays(63));
        var silent = Priorities.Full(TrainingId.Generate(), Priorities.Opening.AddDays(70));
        await Priorities.JoinAsync(waitedFor, member, Moments.Now);
        await Priorities.JoinAsync(silent, member, Moments.Now);
        TrainingSessionPlanningDomainService.ChangeDelivery(
            silent.Session, silent.Calendar, Deliveries.Onsite(3), Moments.Now.AddDays(1)).ShouldBeSuccess();
        var deadline = silent.Session.WaitingEntries.Single().ExpiresAt!.Value;
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.AddRange(waitedFor.Session, silent.Session);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var query = new WaitingEntryQuery(read);

        (await query.GetAsync(silent.Session.Id.Value, member.Value, deadline)).Should().BeNull("the seat was left without an answer");
        (await query.GetAsync(waitedFor.Session.Id.Value, member.Value, deadline)).Should().NotBeNull();
        (await query.GetPriorityAsync(training.Value, member.Value, deadline))!.TrainingSessionId.Should().Be(waitedFor.Session.Id.Value);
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
