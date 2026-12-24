using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// WAI-16. A member who declines an onsite seat, or lets its deadline pass, loses every request they had made for the
/// training by then. A seat taken back from them costs nothing (ADR 0213).
/// </summary>
public sealed class DeclinedSeatTests
{
    private static readonly TrainingId Training = TrainingId.Generate();
    private static readonly UserId Zoe = UserId.Generate();
    private static readonly UserId Marc = UserId.Generate();

    /// <summary>
    /// Whatever offered the seat, declining it counts at that instant, and silence counts at the deadline, however
    /// late the worker is. An offer that ends with the enrollment close can be declined before it.
    /// </summary>
    /// <param name="offer">What offered the seat.</param>
    /// <param name="silent">Whether the member never answers.</param>
    [Theory]
    [InlineData("Ordinary", false)]
    [InlineData("Ordinary", true)]
    [InlineData("Priority", false)]
    [InlineData("Priority", true)]
    [InlineData("Late", false)]
    [InlineData("Late", true)]
    [InlineData("CutShort", false)]
    public async Task ASeat_DeclinedOrLeftUnanswered_IsDeclinedOnce(string offer, bool silent)
    {
        var (session, now) = await OfferedAsync(offer);
        var entry = session.Session.WaitingEntries.Single();
        var deadline = entry.ExpiresAt!.Value;

        if (silent)
        {
            session.Session.ExpireOffers(deadline.AddTicks(-1)).ShouldBeSuccess();
            Declined(session).Should().BeEmpty("they can still answer");
            session.Session.ExpireOffers(deadline.AddHours(1)).ShouldBeSuccess();
            session.Session.ExpireOffers(deadline.AddHours(2)).ShouldBeSuccess();
        }
        else
        {
            session.Session.LeaveWaitingList(Zoe, entry.Id, now.AddHours(1)).ShouldBeSuccess();
            session.Session.ExpireOffers(deadline).ShouldBeSuccess();
        }

        session.Session.WaitingEntries.Should().BeEmpty();
        Declined(session).Should().Equal(new SeatOfferDeclinedDomainEvent(
            session.Session.Id, Refusal(Zoe, silent ? deadline : now.AddHours(1))));
    }

    /// <summary>
    /// A deadline that passed before the worker ran counts all the same, whichever change of the session comes first.
    /// </summary>
    /// <param name="change">What happens to the session after the deadline.</param>
    /// <param name="offer">What offered the seat.</param>
    [Theory]
    [InlineData("Canceled", "Ordinary")]
    [InlineData("Canceled", "Priority")]
    [InlineData("Canceled", "Late")]
    [InlineData("TrainingWithdrawn", "Ordinary")]
    [InlineData("Unpublished", "Priority")]
    [InlineData("InvitedAgain", "Late")]
    [InlineData("SeatsOffered", "Priority")]
    [InlineData("Left", "Ordinary")]
    [InlineData("Released", "Ordinary")]
    [InlineData("SeatTakenElsewhere", "Priority")]
    [InlineData("SeatTakenElsewhere", "Ordinary")]
    [InlineData("DeclinedElsewhere", "Ordinary")]
    public async Task ADeadlineThatPassed_CountsWhateverNoticesIt(string change, string offer)
    {
        var (session, _) = await OfferedAsync(offer);
        var entry = session.Session.WaitingEntries.Single();
        var deadline = entry.ExpiresAt!.Value;
        var now = deadline.AddMinutes(1);

        (change switch
        {
            "Canceled" => TrainingSessionPlanningDomainService.Cancel(session.Session, session.Calendar, Cancellations.ByTheTrainer(now)),
            "TrainingWithdrawn" => TrainingSessionPlanningDomainService.WithdrawTraining(
                session.Session, session.Calendar, TrainingWithdrawal.Final, now),
            "Unpublished" => session.Session.Unpublish(now),
            "InvitedAgain" => session.Session.InviteAfterClose(Zoe, DeliveryChoice.Onsite, now),
            "SeatsOffered" => await OfferAsync(session, now, await Priorities.WaitedForAsync(Training, Marc)),
            "Left" => session.Session.LeaveWaitingList(Zoe, entry.Id, now),
            "Released" => session.Session.ReleaseWaitingEntry(Zoe, now),
            "SeatTakenElsewhere" => EnrollmentDomainService.EndPriority([session.Session], Zoe, now),
            _ => EnrollmentDomainService.EndRequests([session.Session], Refusal(Zoe, deadline.AddDays(-1)), now)
        }).ShouldBeSuccess();

        Declined(session).Should().Equal(new SeatOfferDeclinedDomainEvent(session.Session.Id, Refusal(Zoe, deadline)));
        session.Session.WaitingEntries.Should().NotContain(entry);
    }

    /// <summary>
    /// Nothing is declined when enrollment closes on the offer, when the session is called off, when the member may no
    /// longer enroll or erases their account, when they take a seat, or when the seat was a remote one. A seat declined
    /// in another session leaves this one to be answered.
    /// </summary>
    /// <param name="road">How the offer ends.</param>
    /// <param name="offer">What offered the seat.</param>
    [Theory]
    [InlineData("Closed", "CutShort")]
    [InlineData("LeftAfterTheClose", "CutShort")]
    [InlineData("Canceled", "Ordinary")]
    [InlineData("Canceled", "Priority")]
    [InlineData("Canceled", "Late")]
    [InlineData("TrainingWithdrawn", "Ordinary")]
    [InlineData("Released", "Ordinary")]
    [InlineData("Released", "Priority")]
    [InlineData("Taken", "Ordinary")]
    [InlineData("Taken", "Priority")]
    [InlineData("TakenRemotely", "Ordinary")]
    [InlineData("SeatTakenElsewhere", "Priority")]
    [InlineData("DeclinedElsewhere", "Ordinary")]
    [InlineData("DeclinedElsewhere", "Priority")]
    [InlineData("Left", "Remote")]
    [InlineData("Expired", "Remote")]
    [InlineData("Left", "None")]
    public async Task ASeatTakenBackOrAnswered_IsNotDeclined(string road, string offer)
    {
        var (session, now) = await OfferedAsync(offer);
        var entry = session.Session.WaitingEntries.Single();
        var end = entry.ExpiresAt;
        now = now.AddMinutes(30);

        (road switch
        {
            "Closed" or "Expired" => session.Session.ExpireOffers(end!.Value),
            "LeftAfterTheClose" => session.Session.LeaveWaitingList(Zoe, entry.Id, end!.Value),
            "Left" => session.Session.LeaveWaitingList(Zoe, entry.Id, now),
            "Canceled" => TrainingSessionPlanningDomainService.Cancel(session.Session, session.Calendar, Cancellations.ByTheTrainer(now)),
            "TrainingWithdrawn" => TrainingSessionPlanningDomainService.WithdrawTraining(
                session.Session, session.Calendar, TrainingWithdrawal.Final, now),
            "Released" => session.Session.ReleaseWaitingEntry(Zoe, now),
            "SeatTakenElsewhere" => EnrollmentDomainService.EndPriority([session.Session], Zoe, now),
            "DeclinedElsewhere" => EnrollmentDomainService.EndRequests([session.Session], Refusal(Zoe, now), now),
            _ => await TakeAsync(session, entry, remotely: road == "TakenRemotely", now)
        }).ShouldBeSuccess();

        Declined(session).Should().BeEmpty();
        session.Session.WaitingEntries.Select(kept => (kept.Member, kept.RequestedAt)).Should().Equal(road switch
        {
            "Closed" or "Canceled" or "TrainingWithdrawn" => [(Zoe, (DateTimeOffset?)Moments.Now)],
            "DeclinedElsewhere" => [(Zoe, null)],
            _ => []
        });
    }

    /// <summary>
    /// A class moved ahead of a late invitation's deadline ends the offer when it starts. That is no silence, whether the
    /// worker sees it at once or after the deadline, and the request keeps its priority either way. Leaving it before the
    /// worker ran declines nothing either.
    /// </summary>
    /// <param name="noticed">What happens first once the class has started.</param>
    [Theory]
    [InlineData("AtOnce")]
    [InlineData("Late")]
    [InlineData("Left")]
    public async Task ASessionThatBeginsBeforeTheDeadline_IsNotDeclined(string noticed)
    {
        var (session, deadline) = await InvitedLateAsync(startsBefore: TimeSpan.FromHours(1));
        var start = deadline.AddHours(-1);

        (noticed == "Left"
            ? session.Session.LeaveWaitingList(Zoe, session.Session.WaitingEntries.Single().Id, start)
            : session.Session.ExpireOffers(noticed == "Late" ? deadline.AddMinutes(1) : start)).ShouldBeSuccess();

        Declined(session).Should().BeEmpty();
        session.Session.WaitingEntries.Select(entry => entry.ExpiresAt).Should().Equal(noticed == "Left" ? [] : [null]);
    }

    /// <summary>A class that starts at the very deadline took nothing from the time they had, so the silence counts.</summary>
    [Fact]
    public async Task ASessionThatBeginsAtTheDeadline_LeavesTheSilenceCounted()
    {
        var (session, deadline) = await InvitedLateAsync(startsBefore: TimeSpan.Zero);

        session.Session.ExpireOffers(deadline).ShouldBeSuccess();

        Declined(session).Should().Equal(new SeatOfferDeclinedDomainEvent(session.Session.Id, Refusal(Zoe, deadline)));
        session.Session.WaitingEntries.Should().BeEmpty();
    }

    /// <summary>
    /// AC-WAI-12. Zoé waited for a session that is over and still waits for two full ones. A seat is offered to her in
    /// one of these, and another is held for her before an opening. Once she declines elsewhere her requests are gone,
    /// and both seats stay hers to answer for. A cancellation then gives her nothing back, and the next pass serves Marc.
    /// </summary>
    [Fact]
    public async Task EndRequests_AfterADeclinedSeat_LeavesOnlyTheSeatsStillToBeAnswered()
    {
        var over = await Priorities.WaitedForAsync(Training, Zoe, Marc);
        var running = Priorities.Full(Training, Priorities.Opening.AddDays(63));
        var offering = Priorities.Full(Training, Priorities.Opening.AddDays(70));
        await Priorities.JoinAsync(running, Zoe, Moments.Now.AddDays(1));
        await Priorities.JoinAsync(offering, Zoe, Moments.Now.AddDays(1));
        var next = Priorities.Next(Training, seats: 1);
        (await Priorities.ServeAsync(next, Priorities.Start, over, running, offering)).Should().Equal(Zoe);
        TrainingSessionPlanningDomainService.ChangeDelivery(
            offering.Session, offering.Calendar, Deliveries.Onsite(3), Priorities.Start.AddDays(1)).ShouldBeSuccess();
        var now = Priorities.Start.AddDays(2);

        EnrollmentDomainService.EndRequests([over.Session, running.Session, offering.Session, next.Session], Refusal(Zoe, now), now).ShouldBeSuccess();

        running.Session.WaitingEntries.Should().BeEmpty();
        over.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
        offering.Session.WaitingEntries.Select(entry => (entry.Member, entry.ExpiresAt))
            .Should().Equal((Zoe, Priorities.Start.AddDays(4)));
        next.Session.WaitingEntries.Select(entry => (entry.Member, entry.ExpiresAt)).Should().Equal((Zoe, Priorities.Start.AddDays(7)));
        new[] { over, running, offering, next }.SelectMany(Declined).Should().BeEmpty("only the first seat was declined");
        foreach (var canceled in new[] { offering, next })
        {
            TrainingSessionPlanningDomainService.Cancel(canceled.Session, canceled.Calendar, Cancellations.ByTheTrainer(now)).ShouldBeSuccess();
            canceled.Session.WaitingEntries.Should().BeEmpty();
        }

        var another = Priorities.Next(Training);
        (await Priorities.ServeAsync(another, now, over, running, offering, next)).Should().Equal(Marc);
    }

    /// <summary>
    /// Whoever kept a seat after declining another may ask in that list again. That request is new, asking once more
    /// changes nothing, and it comes back when the session is canceled.
    /// </summary>
    [Fact]
    public async Task JoinWaitingList_WhileASeatIsStillToBeAnswered_MakesANewRequestOnce()
    {
        var (session, now) = await OfferedAsync("Ordinary");
        // The seat she declines was held before an opening, so it had used up the request she made here.
        EnrollmentDomainService.EndPriority([session.Session], Zoe, now).ShouldBeSuccess();
        EnrollmentDomainService.EndRequests([session.Session], Refusal(Zoe, now), now).ShouldBeSuccess();

        await Priorities.JoinAsync(session, Zoe, now.AddMinutes(1));
        await Priorities.JoinAsync(session, Zoe, now.AddMinutes(2));

        TrainingSessionPlanningDomainService.Cancel(session.Session, session.Calendar, Cancellations.ByTheTrainer(now.AddMinutes(3))).ShouldBeSuccess();
        session.Session.WaitingEntries.Should().ContainSingle().Which.RequestedAt.Should().Be(now.AddMinutes(1));
    }

    /// <summary>
    /// Zoé asks again in the list where she kept a seat, and enrollment closes before she answers. Marc has waited there
    /// since before that new request, so the trainer's late invitation is his. Asking twice costs him nothing.
    /// </summary>
    [Fact]
    public async Task JoinWaitingList_AfterADeclinedSeatElsewhere_RanksBehindWhoeverWaitedMeanwhile()
    {
        var (session, now) = await OfferedAsync("CutShort");
        await Priorities.JoinAsync(session, Marc, now);
        EnrollmentDomainService.EndRequests([session.Session], Refusal(Zoe, now.AddHours(1)), now.AddHours(1)).ShouldBeSuccess();

        await Priorities.JoinAsync(session, Zoe, now.AddHours(2));
        await Priorities.JoinAsync(session, Marc, now.AddHours(3));

        var close = session.Session.EnrollmentPeriod!.ClosesAt;
        session.Session.InviteAfterClose(null, DeliveryChoice.Onsite, close).ShouldBeSuccess();
        session.Session.WaitingEntries.Where(entry => entry.ExpiresAt > close).Select(entry => entry.Member).Should().Equal(Marc);
        session.Session.WaitingEntries.Select(entry => (entry.Member, entry.RequestedAt)).Should().BeEquivalentTo(
            [(Marc, (DateTimeOffset?)now), (Zoe, now.AddHours(2))]);
    }

    /// <summary>
    /// Zoé let a seat pass, and nobody has noticed yet. Marc waits behind her, declines a seat in another session, and that
    /// refusal is what notices her silence. The seat goes to whoever is next, not to nobody.
    /// </summary>
    [Fact]
    public async Task EndRequests_WhenItNoticesASilence_ServesTheNextMember()
    {
        var (session, now) = await OfferedAsync("Ordinary");
        var toto = UserId.Generate();
        await Priorities.JoinAsync(session, Marc, now);
        await Priorities.JoinAsync(session, toto, now);
        var noticed = session.Session.WaitingEntries.Single(entry => entry.Member == Zoe).ExpiresAt!.Value.AddSeconds(1);

        EnrollmentDomainService.EndRequests([session.Session], Refusal(Marc, noticed), noticed).ShouldBeSuccess();

        session.Session.WaitingEntries.Select(entry => (entry.Member, entry.ExpiresAt)).Should().Equal((toto, noticed.AddDays(3)));
    }

    /// <summary>
    /// An offer the close cuts short normally leaves its member a place. After they declined a seat elsewhere it leaves
    /// none, so the trainer's late invitation goes to the next member who waits.
    /// </summary>
    [Fact]
    public async Task EndRequests_BeforeTheCloseCutsAnOfferShort_LeavesNoPlaceInTheList()
    {
        var (session, now) = await OfferedAsync("CutShort");
        await Priorities.JoinAsync(session, Marc, now);

        EnrollmentDomainService.EndRequests([session.Session], Refusal(Zoe, now.AddHours(1)), now.AddHours(1)).ShouldBeSuccess();

        session.Session.WaitingEntries.Should().HaveCount(2, "she can still accept");
        var close = session.Session.EnrollmentPeriod!.ClosesAt;
        session.Session.InviteAfterClose(null, DeliveryChoice.Onsite, close).ShouldBeSuccess();
        session.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
    }

    /// <summary>
    /// What was asked before the refusal ends, and what is asked from that instant on is new and stays. A deadline is
    /// exclusive too. An invitation sent to somebody who asked for nothing is no request.
    /// </summary>
    /// <param name="ticks">How far from the refusal the other request was made.</param>
    /// <param name="kept">Whether it stays.</param>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public async Task EndRequests_AroundTheRefusal_KeepsOnlyWhatWasAskedSince(int ticks, bool kept)
    {
        var declinedAt = Priorities.Start;
        var running = Priorities.Full(Training, Priorities.Opening.AddDays(63), Deliveries.Hybrid(2));
        await Priorities.JoinAsync(running, Zoe, declinedAt.AddTicks(ticks));

        EnrollmentDomainService.EndRequests([running.Session], Refusal(Zoe, declinedAt), declinedAt.AddMinutes(1)).ShouldBeSuccess();

        running.Session.WaitingEntries.Should().HaveCount(kept ? 1 : 0);
        var invited = running.Session.EnrollmentPeriod!.ClosesAt;
        running.Session.InviteAfterClose(Marc, DeliveryChoice.Remote, invited).ShouldBeSuccess();
        EnrollmentDomainService.EndRequests([running.Session], Refusal(Marc, invited.AddHours(1)), invited.AddHours(1)).ShouldBeSuccess();
        running.Session.WaitingEntries.Should().Contain(entry => entry.Member == Marc, "the trainer invited him on their own initiative");
    }

    /// <summary>
    /// Until the worker has seen a seat left without an answer, the requests made before its deadline give no priority
    /// any more. One made since then does, from its own rank.
    /// </summary>
    /// <param name="offer">What offered the seat.</param>
    /// <param name="asksAgain">Whether the member asked in another list from the deadline on.</param>
    [Theory]
    [InlineData("Ordinary", false)]
    [InlineData("Ordinary", true)]
    [InlineData("Priority", false)]
    [InlineData("Priority", true)]
    public async Task OfferPrioritySeats_BeforeTheWorkerSawTheSilence_CountsOnlyANewRequest(string offer, bool asksAgain)
    {
        var (silent, _) = await OfferedAsync(offer);
        var deadline = silent.Session.WaitingEntries.Single().ExpiresAt!.Value;
        var over = await Priorities.WaitedForAsync(Training, Zoe, Marc);
        var full = Priorities.Full(Training, Priorities.Opening.AddDays(63));
        if (asksAgain)
        {
            await Priorities.JoinAsync(full, Zoe, deadline);
        }

        var now = deadline.AddMinutes(1);
        var next = Priorities.Next(Training, opening: deadline.AddDays(8));

        (await Priorities.ServeAsync(next, now, silent, over, full)).Should().Equal(asksAgain ? [Marc, Zoe] : [Marc]);
        next.Session.WaitingEntries.Where(entry => entry.Member == Zoe).Select(entry => entry.RequestedAt)
            .Should().Equal(asksAgain ? [deadline] : []);

        // The worker sees the old silence at last: the seat the new request gave stays.
        EnrollmentDomainService.EndRequests([next.Session, full.Session], Refusal(Zoe, deadline), now.AddMinutes(1)).ShouldBeSuccess();
        next.Session.WaitingEntries.Should().HaveCount(asksAgain ? 2 : 1);
    }

    /// <summary>
    /// A member who asks again in a list where they still stood, before the worker saw their silence elsewhere, makes a
    /// new request at the back. The worker that comes late leaves it.
    /// </summary>
    [Fact]
    public async Task EndRequestLeftBehind_ThenJoining_MakesANewRequestTheLateWorkerLeaves()
    {
        var (silent, _) = await OfferedAsync("Priority");
        var deadline = silent.Session.WaitingEntries.Single().ExpiresAt!.Value;
        var running = Priorities.Full(Training, Priorities.Opening.AddDays(63));
        await Priorities.JoinAsync(running, Zoe, Moments.Now);
        await Priorities.JoinAsync(running, Marc, Moments.Now);
        var former = running.Session.WaitingEntries.Single(entry => entry.Member == Zoe);
        EnrollmentDomainService.EndRequestLeftBehind(running.Session, [silent.Session], Zoe, deadline.AddTicks(-1)).ShouldBeSuccess();
        running.Session.WaitingEntries.Should().Contain(former, "they can still answer");

        var now = deadline.AddMinutes(1);
        EnrollmentDomainService.EndRequestLeftBehind(running.Session, [silent.Session], Marc, now).ShouldBeSuccess();
        running.Session.WaitingEntries.Should().HaveCount(2, "that silence was not his");
        EnrollmentDomainService.EndRequestLeftBehind(running.Session, [silent.Session], Zoe, now).ShouldBeSuccess();
        await Priorities.JoinAsync(running, Zoe, now);
        EnrollmentDomainService.EndRequests([running.Session], Refusal(Zoe, deadline), now.AddMinutes(1)).ShouldBeSuccess();

        running.Session.WaitingEntries.OrderBy(entry => entry.Position).Select(entry => (entry.Member, entry.RequestedAt))
            .Should().Equal((Marc, Moments.Now), (Zoe, now));
        running.Session.WaitingEntries.Should().NotContain(former);
    }

    private static DeclinedOffer Refusal(UserId member, DateTimeOffset declinedAt)
        => DeclinedOffer.Create(member, declinedAt).ShouldBeSuccess();

    private static IEnumerable<SeatOfferDeclinedDomainEvent> Declined(PlannedSession session)
        => session.Session.DomainEvents.OfType<SeatOfferDeclinedDomainEvent>();

    // A session where Zoé alone waits, with the offer the test asks for, and the instant it was made.
    private static async Task<(PlannedSession Session, DateTimeOffset Now)> OfferedAsync(string offer)
    {
        if (offer == "Priority")
        {
            var next = Priorities.Next(Training, seats: 1);
            await Priorities.ServeAsync(next, Priorities.Start, await Priorities.WaitedForAsync(Training, Zoe));
            next.Session.ClearDomainEvents();
            return (next, Priorities.Start);
        }

        // Five days between the close and the first class leave a late invitation its twenty-four hours.
        var start = Moments.ScheduleIn(30).StartsAt;
        var close = start.AddDays(-5);
        var full = Priorities.Full(Training, start, Deliveries.Hybrid(2), close);
        await Priorities.JoinAsync(full, Zoe, Moments.Now);
        var now = offer switch
        {
            "Ordinary" or "None" => Moments.Now.AddDays(1),
            "CutShort" => close.AddDays(-1),
            _ => close.AddMinutes(1)
        };

        if (offer == "Remote")
        {
            full.Session.LeaveWaitingList(Zoe, full.Session.WaitingEntries.Single().Id, now).ShouldBeSuccess();
            full.Session.InviteAfterClose(Zoe, DeliveryChoice.Remote, now).ShouldBeSuccess();
        }
        else if (offer != "None")
        {
            TrainingSessionPlanningDomainService.ChangeDelivery(full.Session, full.Calendar, Deliveries.Hybrid(3), now).ShouldBeSuccess();
        }

        if (offer == "Late")
        {
            full.Session.InviteAfterClose(null, DeliveryChoice.Onsite, now).ShouldBeSuccess();
        }

        full.Session.WaitingEntries.Single().ExpiresAt.HasValue.Should().Be(offer != "None");
        full.Session.ClearDomainEvents();
        return (full, now);
    }

    // A late invitation, then the only class moved that long before its deadline.
    private static async Task<(PlannedSession Session, DateTimeOffset Deadline)> InvitedLateAsync(TimeSpan startsBefore)
    {
        var (session, now) = await OfferedAsync("Late");
        var deadline = session.Session.WaitingEntries.Single().ExpiresAt!.Value;
        var start = deadline - startsBefore;
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session.Session, session.Calendar, session.Session.OnlyOccurrenceId(),
            OccurrenceSchedule.Create(start, start.AddHours(3)).ShouldBeSuccess(), RescheduleReason.Unforeseen, Cancellations.Trainer,
            now.AddMinutes(1)).ShouldBeSuccess();
        return (session, deadline);
    }

    private static async Task<Result> TakeAsync(PlannedSession session, WaitingEntry offer, bool remotely, DateTimeOffset now)
        => (await EnrollmentDomainService.EnrollAsync(session.Session, EnrollmentId.Generate(), Zoe, null,
                remotely ? DeliveryChoice.Remote : DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), now,
                offerId: remotely ? null : offer.Id,
                reviewedOffer: LateOfferRevision.For(session.Session, offer.Id, DeliveryChoice.Onsite)))
            .Match(_ => Result.Success(), Result.Failure);

    private static Task<Result> OfferAsync(PlannedSession session, DateTimeOffset now, PlannedSession other)
        => EnrollmentDomainService.OfferPrioritySeatsAsync(session.Session, [other.Session],
            new ParticipantVerifications(), new EnrollmentQuestions(), (_, _) => Task.FromResult<TrainerId?>(null), now);
}
