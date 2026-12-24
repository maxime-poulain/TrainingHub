using AwesomeAssertions;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// The members who waited for one session of a training are served first in the next one, in the ten days before
/// it opens to everybody (WAI-12 to WAI-14, ADR 0213).
/// </summary>
public sealed class WaitingPriorityTests
{
    private static readonly TrainingId Training = TrainingId.Generate();

    // Monday 10 May 2027 at 10:00 in Brussels, and the instants of AC-WAI-07 and AC-WAI-08 around it.
    private static readonly DateTimeOffset Opening = Priorities.Opening;
    private static readonly DateTimeOffset PriorityStarts = Opening.AddDays(-10);

    private static readonly UserId Zoe = UserId.Generate();
    private static readonly UserId Marc = UserId.Generate();

    /// <summary>
    /// AC-WAI-07, AC-WAI-08. Fifteen members wait and ten seats open on 10 May. The ten who asked first have a
    /// seat held for seven days from 30 April. One declines and one stays silent, and the next two members have
    /// until the opening. From that instant on, the seat nobody took goes to whoever comes first.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_FifteenWaitForTenSeats_ServesThemInOrderUntilTheOpening()
    {
        var members = Enumerable.Range(0, 15).Select(_ => UserId.Generate()).ToArray();
        var earlier = await WaitedForAsync(members);
        var next = Next(seats: 10);

        (await ServeAsync(next, earlier, PriorityStarts.AddTicks(-1))).Should().BeEmpty();
        (await ServeAsync(next, earlier, PriorityStarts)).Should().Equal(members[..10]);

        next.Session.WaitingEntries.Select(entry => entry.Member).Should().Equal(members[..10]);
        next.Session.WaitingEntries.Should().OnlyContain(entry => entry.ExpiresAt == PriorityStarts.AddDays(7));
        next.Session.DomainEvents.OfType<SeatOfferedDomainEvent>().Select(offer => offer.Member).Should().Equal(members[..10]);
        next.Session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().OnlyContain(offer =>
            offer.AcceptancePeriod.OpensAt == PriorityStarts && offer.AcceptancePeriod.ClosesAt == PriorityStarts.AddDays(7));
        (await ServeAsync(next, earlier, PriorityStarts)).Should().BeEmpty("every seat is held");
        (await EnrollAsync(next, UserId.Generate(), PriorityStarts)).ShouldContainError(TrainingSessionErrorCodes.EnrollmentNotOpen);

        var declined = PriorityStarts.AddDays(2);
        next.Session.LeaveWaitingList(members[3], OfferOf(next, members[3]).Id, declined).ShouldBeSuccess();
        await ServeAsync(next, earlier, declined.AddMinutes(1));
        OfferOf(next, members[10]).ExpiresAt.Should().Be(Opening);

        foreach (var member in members[..9].Except([members[3]]))
        {
            (await AcceptAsync(next, member, declined.AddDays(1))).ShouldBeSuccess();
        }

        var silent = PriorityStarts.AddDays(7);
        (await AcceptAsync(next, members[9], silent)).ShouldContainError(TrainingSessionErrorCodes.OfferExpired);
        next.Session.ExpireOffers(silent).ShouldBeSuccess();
        await ServeAsync(next, earlier, silent);
        next.Session.WaitingEntries.Select(entry => entry.Member).Should().Equal(members[10], members[11]);
        next.Session.WaitingEntries.Should().OnlyContain(entry => entry.ExpiresAt == Opening);

        // Nobody has run the worker yet: the deadline alone frees the two seats at the opening.
        (await AcceptAsync(next, members[11], Opening)).ShouldContainError(TrainingSessionErrorCodes.OfferExpired);
        (await ServeAsync(next, earlier, Opening)).Should().BeEmpty();
        (await EnrollAsync(next, UserId.Generate(), Opening)).ShouldBeSuccess();
        (await EnrollAsync(next, UserId.Generate(), Opening)).ShouldBeSuccess();
        (await EnrollAsync(next, UserId.Generate(), Opening)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
    }

    /// <summary>
    /// AC-WAI-11. A session published two days before its opening gives those two days, and one published with its
    /// enrollment open gives none.
    /// </summary>
    /// <param name="hoursBeforeTheOpening">How long before the opening the session is published.</param>
    [Theory]
    [InlineData(48)]
    [InlineData(0)]
    public async Task OfferPrioritySeats_PublishedLessThanTenDaysBeforeTheOpening_LastsTheTimeLeft(int hoursBeforeTheOpening)
    {
        var published = Opening.AddHours(-hoursBeforeTheOpening);
        var earlier = await WaitedForAsync(Zoe);
        var next = Next(published: published);

        await ServeAsync(next, earlier, published);

        if (hoursBeforeTheOpening > 0)
        {
            OfferOf(next, Zoe).ExpiresAt.Should().Be(Opening);
        }
        else
        {
            next.Session.WaitingEntries.Should().BeEmpty();
            earlier.Session.WaitingEntries.Should().ContainSingle().Which.PrioritySpent.Should().BeFalse();
        }
    }

    /// <summary>
    /// AC-WAI-13. A seat is held only while twenty-four elapsed hours or more are left before the opening, that instant
    /// included. Below it nobody is served and everybody keeps their requests.
    /// </summary>
    /// <param name="ticks">How far from twenty-four hours before the opening the session is published.</param>
    /// <param name="served">Whether the member is offered a seat.</param>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task OfferPrioritySeats_AroundTwentyFourHoursBeforeTheOpening_LeavesTimeToAnswerOrMakesNoOffer(int ticks, bool served)
    {
        var published = Opening.AddHours(-24).AddTicks(ticks);
        var earlier = await WaitedForAsync(Zoe);
        var next = Next(published: published);

        (await ServeAsync(next, earlier, published)).Should().Equal(served ? [Zoe] : []);

        if (served)
        {
            OfferOf(next, Zoe).ExpiresAt.Should().Be(Opening);
        }
        else
        {
            next.Session.PriorityServedAt.Should().BeNull();
            earlier.Session.WaitingEntries.Should().ContainSingle().Which.PrioritySpent.Should().BeFalse();
            (await ServeAsync(Next(opening: Opening.AddDays(30)), earlier, Opening.AddDays(20))).Should().Equal(Zoe);
        }
    }

    /// <summary>
    /// AC-WAI-13. The bound holds for whoever comes next too. A seat declined during the last twenty-four hours is held
    /// for nobody, the next member keeps their request, and an offer already made keeps its deadline.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_ASeatDeclinedInTheLastTwentyFourHours_WaitsForTheOpening()
    {
        var (paul, late) = (UserId.Generate(), Opening.AddHours(-24).AddTicks(1));
        var earlier = await WaitedForAsync(Zoe, Marc, paul);
        var next = Next(seats: 2, published: Opening.AddDays(-2));
        await ServeAsync(next, earlier, Opening.AddDays(-2));
        next.Session.LeaveWaitingList(Zoe, OfferOf(next, Zoe).Id, late).ShouldBeSuccess();

        (await ServeAsync(next, earlier, late)).Should().BeEmpty();

        var held = next.Session.WaitingEntries.Should().ContainSingle().Which;
        (held.Member, held.ExpiresAt).Should().Be((Marc, Opening));
        OfferOf(earlier, paul).PrioritySpent.Should().BeFalse();
        (await AcceptAsync(next, Marc, Opening.AddTicks(-1))).ShouldBeSuccess();
        (await EnrollAsync(next, UserId.Generate(), Opening)).ShouldBeSuccess();
    }

    /// <summary>
    /// WAI-12. An opening brought within twenty-four hours serves nobody, and one moved away again serves the same members.
    /// </summary>
    [Fact]
    public async Task ChangeEnrollmentPeriod_ToAnOpeningWithinTwentyFourHours_ServesNobodyUntilItMovesAway()
    {
        var earlier = await WaitedForAsync(Zoe);
        var next = Next();
        var now = PriorityStarts.AddDays(-1);
        void OpenAt(DateTimeOffset opening) => next.Session.ChangeEnrollmentPeriod(
            EnrollmentPeriod.Create(opening, next.Session.EnrollmentPeriod!.ClosesAt).ShouldBeSuccess(), now).ShouldBeSuccess();

        OpenAt(now.AddHours(23));
        (await ServeAsync(next, earlier, now)).Should().BeEmpty();
        OpenAt(now.AddHours(25));

        (await ServeAsync(next, earlier, now)).Should().Equal(Zoe);
        OfferOf(next, Zoe).ExpiresAt.Should().Be(now.AddHours(25));
    }

    /// <summary>
    /// AC-WAI-10. The priority ends exactly twelve months after the first class of the session waited for, that
    /// instant excluded, whether or not the worker recorded it.
    /// </summary>
    /// <param name="ticks">How far from that end the seats are offered.</param>
    /// <param name="served">Whether the member is offered one.</param>
    /// <param name="recorded">Whether the worker saw the session begin.</param>
    [Theory]
    [InlineData(-1, true, true)]
    [InlineData(-1, true, false)]
    [InlineData(0, false, true)]
    [InlineData(0, false, false)]
    public async Task OfferPrioritySeats_AroundTwelveMonthsAfterTheFirstClass_StopsAtThatInstant(int ticks, bool served, bool recorded)
    {
        var earlier = await WaitedForAsync(Zoe);
        var start = earlier.Session.FirstScheduledStart!.Value;
        var end = start.AddMonths(12);
        if (recorded)
        {
            earlier.Session.ExpireOffers(start).ShouldBeSuccess();
            earlier.Session.WaitingEntries.Single().PriorityEndsAt.Should().Be(end);
        }

        var next = Next(opening: end.AddDays(5));

        await ServeAsync(next, earlier, end.AddTicks(ticks));

        next.Session.WaitingEntries.Should().HaveCount(served ? 1 : 0);
        earlier.Session.ExpireOffers(end).ShouldBeSuccess();
        earlier.Session.WaitingEntries.Should().BeEmpty("the request is over, used or not");
    }

    /// <summary>
    /// WAI-14. A class that awaits a new date counts by its former slot only when no other class has a date: the
    /// first of the former slots when all do, and otherwise the first class that kept its date.
    /// </summary>
    /// <param name="postponed">How many of the two classes lost their date, the first one before the second.</param>
    /// <param name="countsFrom">Which of the two the twelve months run from.</param>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 0)]
    public async Task OfferPrioritySeats_WhenClassesLostTheirDate_CountsFromTheFirstClassLeftOrTheFirstFormerSlot(int postponed, int countsFrom)
    {
        var earlier = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(2));
        earlier.Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        earlier.Session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        await JoinAsync(earlier, Zoe, Moments.Now);
        var classes = earlier.Session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        foreach (var day in classes[..postponed])
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(earlier.Session, earlier.Calendar, day.Id, Moments.Now.AddDays(1)).ShouldBeSuccess();
        }

        var end = classes[countsFrom].Schedule.StartsAt.AddMonths(12);
        var next = Next(opening: end.AddDays(5));

        (await ServeAsync(next, earlier, end)).Should().BeEmpty();
        (await ServeAsync(next, earlier, end.AddTicks(-1))).Should().Equal(Zoe);
    }

    /// <summary>
    /// WAI-14. A session whose only class never gets a new date stays published and never begins. Its requests still
    /// end twelve months after the former slot, one already used and an offer cut short by the close included, and no
    /// account stays on its list.
    /// </summary>
    [Fact]
    public async Task ExpireOffers_WhenTheOnlyClassNeverGetsANewDate_EndsEveryRequestTwelveMonthsAfterItsFormerSlot()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        var end = earlier.Session.FirstScheduledStart!.Value.AddMonths(12);
        var close = earlier.Session.EnrollmentPeriod!.ClosesAt;
        TrainingSessionPlanningDomainService.ChangeDelivery(earlier.Session, earlier.Calendar, Deliveries.Onsite(3), close.AddHours(-2))
            .ShouldBeSuccess();
        OfferOf(earlier, Zoe).ExpiresAt.Should().Be(close);
        TrainingSessionPlanningDomainService.PostponeWithoutDate(earlier.Session, earlier.Calendar,
            earlier.Session.OnlyOccurrenceId(), close.AddHours(-1)).ShouldBeSuccess();
        EnrollmentDomainService.EndPriority([earlier.Session], Marc, close.AddHours(-1)).ShouldBeSuccess();

        earlier.Session.ExpireOffers(end.AddTicks(-1)).ShouldBeSuccess();
        earlier.Session.WaitingEntries.Select(entry => entry.Member).Should().Equal(Zoe, Marc);

        earlier.Session.ExpireOffers(end).ShouldBeSuccess();

        earlier.Session.WaitingEntries.Should().BeEmpty();
        earlier.Session.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// WAI-13, decided by the project owner on 23 December 2026. A member with another class at those hours is
    /// offered the seat like anybody. The overlap refuses their acceptance and costs them nothing, but declining
    /// uses up their priority.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_AMemberWithAnotherClassAtThoseHours_GetsTheOfferAndAnswersIt()
    {
        var earlier = await WaitedForAsync(Zoe);
        var next = Next();
        await ServeAsync(next, earlier, PriorityStarts);
        var offer = OfferOf(next, Zoe);
        var clash = next.Session.Occurrences.Single().Schedule;

        (await AcceptAsync(next, Zoe, PriorityStarts, commitments: [clash]))
            .ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);

        next.Session.WaitingEntries.Should().Contain(offer);
        next.Session.LeaveWaitingList(Zoe, offer.Id, PriorityStarts.AddDays(1)).ShouldBeSuccess();
        var third = Next();
        (await ServeAsync(third, [earlier, next], PriorityStarts.AddDays(1))).Should().BeEmpty();
        third.Session.WaitingEntries.Should().BeEmpty();
    }

    /// <summary>
    /// WAI-13, WAI-16. Their silence ends the priority as well, and a new request in a full session ranks them again,
    /// from that request.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_AfterASilentOffer_RanksTheMemberByTheirNewRequest()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        var next = Next(seats: 1);
        await ServeAsync(next, earlier, PriorityStarts);
        next.Session.ExpireOffers(PriorityStarts.AddDays(7)).ShouldBeSuccess();
        next.Session.WaitingEntries.Should().BeEmpty();
        earlier.Session.WaitingEntries.Select(entry => entry.Member).Should().Equal(Marc);

        var later = Full(start: Opening.AddDays(63));
        await JoinAsync(later, Zoe, PriorityStarts.AddDays(8));
        await ServeAsync(next, [earlier, later], PriorityStarts.AddDays(8));
        var fourth = Next();
        await ServeAsync(fourth, [earlier, later, next], PriorityStarts.AddDays(8));

        next.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
        fourth.Session.WaitingEntries.Should().ContainSingle().Which.RequestedAt.Should().Be(PriorityStarts.AddDays(8));
    }

    /// <summary>
    /// WAI-14. Two requests give one seat, at the rank of the older one. The offer uses up both, and the member
    /// keeps their place in the list still running. If that session is canceled before they answer, the rank of
    /// the older request comes back with the latest of the two ends.
    /// </summary>
    [Fact]
    public async Task Cancel_BeforeTheMemberAnswered_GivesBackTheOldestRankAndTheLatestEnd()
    {
        var march = await WaitedForAsync(Zoe);
        var september = Full(start: Opening.AddDays(126));
        await JoinAsync(september, Marc, Moments.Now.AddDays(1));
        await JoinAsync(september, Zoe, Moments.Now.AddDays(2));
        var asked = march.Session.WaitingEntries.Single().RequestedAt;
        var latest = september.Session.FirstScheduledStart!.Value.AddMonths(12);
        var next = Next(seats: 1);

        await ServeAsync(next, [september, march], PriorityStarts);

        next.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
        march.Session.WaitingEntries.Should().BeEmpty("that session is over");
        september.Session.WaitingEntries.Single(entry => entry.Member == Zoe).PrioritySpent.Should().BeTrue();
        september.Session.WaitingEntries.Single(entry => entry.Member == Marc).PrioritySpent.Should().BeFalse();

        TrainingSessionPlanningDomainService.Cancel(next.Session, next.Calendar, Cancellations.ByTheTrainer(PriorityStarts.AddDays(1)))
            .ShouldBeSuccess();

        var kept = next.Session.WaitingEntries.Should().ContainSingle().Which;
        kept.ExpiresAt.Should().BeNull();
        kept.RequestedAt.Should().Be(asked);
        kept.PriorityEndsAt.Should().Be(latest);
        var replacement = Next(seats: 1);
        await ServeAsync(replacement, [september, next], PriorityStarts.AddDays(1));
        replacement.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
    }

    /// <summary>
    /// WAI-13. Somebody who cannot enroll in the new session is passed over and keeps their priority: its own
    /// trainer, an unproved address, a refusal by its trainer or a seat there already.
    /// </summary>
    /// <param name="reason">Why Zoé cannot enroll there.</param>
    [Theory]
    [InlineData("Trainer")]
    [InlineData("Unverified")]
    [InlineData("Refused")]
    [InlineData("Enrolled")]
    public async Task OfferPrioritySeats_AMemberWhoCannotEnroll_IsPassedOverAndKeepsTheirPriority(string reason)
    {
        var earlier = await WaitedForAsync(Zoe);
        var next = Next();

        var result = await EnrollmentDomainService.OfferPrioritySeatsAsync(next.Session, [earlier.Session],
            new ParticipantVerifications(reason != "Unverified"),
            new EnrollmentQuestions(holdsASeat: reason == "Enrolled", wasRefused: reason == "Refused"),
            (_, _) => Task.FromResult(reason == "Trainer" ? next.Session.TrainerId : null), PriorityStarts);

        result.ShouldBeSuccess();
        next.Session.PriorityServedAt.Should().BeNull();
        next.Session.WaitingEntries.Should().BeEmpty();
        earlier.Session.WaitingEntries.Should().ContainSingle().Which.PrioritySpent.Should().BeFalse();
        await ServeAsync(next, earlier, PriorityStarts.AddDays(1));
        OfferOf(next, Zoe).ExpiresAt.Should().Be(PriorityStarts.AddDays(8), "they are the first member served");
    }

    /// <summary>
    /// WAI-13. Whoever cannot enroll holds nobody up: the member who asked next gets the only seat, and the oldest
    /// request stays for another session.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_WhenTheOldestMemberCannotEnroll_ServesTheNextOne()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        var next = Next(seats: 1);

        (await EnrollmentDomainService.OfferPrioritySeatsAsync(next.Session, [earlier.Session], new ParticipantVerifications(unproved: Zoe),
            new EnrollmentQuestions(), (_, _) => Task.FromResult<TrainerId?>(null), PriorityStarts)).ShouldBeSuccess();

        next.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
        var kept = earlier.Session.WaitingEntries.Should().ContainSingle().Which;
        kept.Member.Should().Be(Zoe);
        kept.PrioritySpent.Should().BeFalse();
    }

    /// <summary>
    /// WAI-14. The oldest request ranks a member, and never the place it has in its own list: a later request that
    /// comes first in another list does not count.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_WhenTheOldestRequestIsSecondInItsList_StillRanksItsMember()
    {
        var first = UserId.Generate();
        var earlier = await WaitedForAsync(first, Zoe);
        var (between, later) = (Full(start: Opening.AddDays(63)), Full(start: Opening.AddDays(70)));
        await JoinAsync(between, Marc, Moments.Now.AddDays(1));
        await JoinAsync(later, Zoe, Moments.Now.AddDays(2));

        (await ServeAsync(Next(seats: 2), [earlier, between, later], PriorityStarts)).Should().Equal(first, Zoe);
    }

    /// <summary>
    /// WAI-13. A member who holds a seat here may wait for another full session meanwhile. That request comes first,
    /// and still does not keep the next member from the free seat.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_WhenTheMemberServedAsksElsewhere_ServesTheNextOne()
    {
        var next = Next(seats: 2);
        await ServeAsync(next, await WaitedForAsync(Zoe), PriorityStarts);
        var running = Full(start: Opening.AddDays(63));
        await JoinAsync(running, Zoe, PriorityStarts.AddDays(1));
        await JoinAsync(running, Marc, PriorityStarts.AddDays(2));

        (await ServeAsync(next, running, PriorityStarts.AddDays(2))).Should().Equal(Marc);
    }

    /// <summary>
    /// WAI-14. A seat taken in the training uses the priority up and leaves the member's place in a list still running.
    /// Asking again there changes nothing: the priority does not come back.
    /// </summary>
    [Fact]
    public async Task JoinWaitingList_AgainAfterASeatElsewhere_KeepsThePlaceAndGivesNoPriorityBack()
    {
        var running = Full(start: Opening.AddDays(63));
        await JoinAsync(running, Zoe, Moments.Now);
        EnrollmentDomainService.EndPriority([running.Session], Zoe, PriorityStarts).ShouldBeSuccess();
        var place = OfferOf(running, Zoe);

        await JoinAsync(running, Zoe, PriorityStarts.AddDays(1));

        running.Session.WaitingEntries.Should().ContainSingle().Which.Should().BeSameAs(place);
        (await ServeAsync(Next(), running, PriorityStarts.AddDays(2))).Should().BeEmpty();
    }

    /// <summary>WAI-13. A member holds one priority seat at a time, so a second session opening at once passes them over.</summary>
    [Fact]
    public async Task OfferPrioritySeats_TwoNewSessions_HoldOneSeatPerMember()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        var first = Next(seats: 1);
        var second = Next(seats: 2);

        await ServeAsync(first, [earlier, second], PriorityStarts);
        await ServeAsync(second, [earlier, first], PriorityStarts);

        first.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
        second.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
    }

    /// <summary>
    /// WAI-13. An ordinary offer still open elsewhere is a seat to answer for too: the member is passed over
    /// without losing their priority.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_AMemberWithAnOrdinaryOffer_IsPassedOver()
    {
        var other = Full(start: Opening.AddDays(63));
        await JoinAsync(other, Zoe, Moments.Now);
        TrainingSessionPlanningDomainService.ChangeDelivery(other.Session, other.Calendar, Deliveries.Onsite(3), PriorityStarts)
            .ShouldBeSuccess();
        other.Session.WaitingEntries.Single().ExpiresAt.Should().NotBeNull();
        var next = Next();

        (await ServeAsync(next, other, PriorityStarts)).Should().BeEmpty();

        other.Session.WaitingEntries.Single().PrioritySpent.Should().BeFalse();
    }

    /// <summary>
    /// WAI-13. A list still running keeps the member's place, so it may offer them an ordinary seat beside the priority
    /// one. Taking the ordinary seat releases the priority one, and taking the priority one leaves the other as it was.
    /// </summary>
    /// <param name="ordinary">Whether the member takes the ordinary seat.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AcceptOneOfTwoOffers_OrdinaryOrPriority_ReleasesThePriorityOneAlone(bool ordinary)
    {
        var running = Full(start: Opening.AddDays(63));
        await JoinAsync(running, Zoe, Moments.Now);
        var next = Next(seats: 1);
        await ServeAsync(next, running, PriorityStarts);
        var now = PriorityStarts.AddDays(1);
        TrainingSessionPlanningDomainService.ChangeDelivery(running.Session, running.Calendar, Deliveries.Onsite(3), now).ShouldBeSuccess();
        OfferOf(running, Zoe).ExpiresAt.Should().Be(now.AddDays(3));
        OfferOf(next, Zoe).ExpiresAt.Should().Be(PriorityStarts.AddDays(7));
        var (taken, other) = ordinary ? (running, next) : (next, running);

        (await AcceptAsync(taken, Zoe, now)).ShouldBeSuccess();
        EnrollmentDomainService.EndPriority([other.Session], Zoe, now).ShouldBeSuccess();

        taken.Session.WaitingEntries.Should().BeEmpty();
        other.Session.WaitingEntries.Select(entry => entry.ExpiresAt).Should().Equal(ordinary ? [] : [now.AddDays(3)]);
    }

    /// <summary>
    /// WAI-14, WAI-16. Leaving a list without an offer ends that request alone. It keeps the request made to another session, and the
    /// one a canceled session gave back.
    /// </summary>
    /// <param name="givenBack">Whether the other request is one a canceled session gave back.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LeaveWaitingList_OneOfTwo_KeepsTheRequestMadeInTheOther(bool givenBack)
    {
        var other = await WaitedForAsync(Zoe);
        var running = Full(start: Opening.AddDays(63));
        await JoinAsync(running, Zoe, Moments.Now.AddDays(1));
        if (givenBack)
        {
            var canceled = Next();
            await ServeAsync(canceled, [other, running], PriorityStarts);
            TrainingSessionPlanningDomainService.Cancel(canceled.Session, canceled.Calendar, Cancellations.ByTheTrainer(PriorityStarts)).ShouldBeSuccess();
            other.Session.WaitingEntries.Should().BeEmpty();
            other = canceled;
        }

        running.Session.LeaveWaitingList(Zoe, OfferOf(running, Zoe).Id, PriorityStarts).ShouldBeSuccess();

        (await ServeAsync(Next(), [other, running], PriorityStarts)).Should().Equal(Zoe);
    }

    /// <summary>
    /// WAI-12, LIF-05. While a seat is held before the opening, neither the enrollment period nor the publication
    /// changes. Once the member has answered, both may. Another opening then serves its own first members.
    /// </summary>
    [Fact]
    public async Task ChangeEnrollmentPeriod_WhileASeatIsHeld_WaitsForTheAnswer()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        var next = Next(seats: 1);
        await ServeAsync(next, earlier, PriorityStarts);
        var later = EnrollmentPeriod.Create(Opening.AddDays(1), next.Session.EnrollmentPeriod!.ClosesAt).ShouldBeSuccess();
        var period = next.Session.EnrollmentPeriod;

        next.Session.ChangeEnrollmentPeriod(later, PriorityStarts).ShouldContainError(TrainingSessionErrorCodes.SeatsHeldForPriority);
        next.Session.Unpublish(PriorityStarts).ShouldContainError(TrainingSessionErrorCodes.SeatsHeldForPriority);
        next.Session.EnrollmentPeriod.Should().Be(period);
        next.Session.Status.Should().Be(TrainingSessionStatus.Published);
        next.Session.WaitingEntries.Should().ContainSingle();

        // The deadline is exclusive: at that instant nothing is held, whether or not the worker ran.
        var silent = PriorityStarts.AddDays(7);
        next.Session.ChangeEnrollmentPeriod(later, silent).ShouldBeSuccess();
        await ServeAsync(next, earlier, silent);
        OfferOf(next, Marc).ExpiresAt.Should().Be(Opening.AddDays(1));
        next.Session.LeaveWaitingList(Marc, OfferOf(next, Marc).Id, silent).ShouldBeSuccess();
        next.Session.Unpublish(silent).ShouldBeSuccess();
        next.Session.WaitingEntries.Should().BeEmpty();
        next.Session.PriorityServedAt.Should().BeNull();
    }

    /// <summary>
    /// WAI-13. Another opening has its own ten days, and the first members served in them have seven days, whoever was
    /// served before the former one.
    /// </summary>
    [Fact]
    public async Task ChangeEnrollmentPeriod_ToAnotherOpening_GivesItsFirstMembersSevenDays()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        var next = Next(seats: 1);
        await ServeAsync(next, earlier, PriorityStarts);
        var declined = PriorityStarts.AddDays(1);
        next.Session.LeaveWaitingList(Zoe, OfferOf(next, Zoe).Id, declined).ShouldBeSuccess();
        var opening = Opening.AddDays(20);

        next.Session.ChangeEnrollmentPeriod(
            EnrollmentPeriod.Create(opening, next.Session.EnrollmentPeriod!.ClosesAt).ShouldBeSuccess(), declined).ShouldBeSuccess();
        await ServeAsync(next, earlier, opening.AddDays(-10));

        OfferOf(next, Marc).ExpiresAt.Should().Be(opening.AddDays(-3));
    }

    /// <summary>
    /// WAI-13. The price, the dates and the place may change while a seat is held, and the member then confirms the
    /// new terms. Accepting keeps the seat at that price and takes it before the opening.
    /// </summary>
    /// <param name="moved">Whether the class goes to another place, rather than the price changing.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AcceptPriorityOffer_AfterTheTermsChanged_AsksForTheNewOnes(bool moved)
    {
        var earlier = await WaitedForAsync(Zoe);
        var next = Next(seats: 2);
        await ServeAsync(next, earlier, PriorityStarts);
        var reviewed = LateOfferRevision.For(next.Session, OfferOf(next, Zoe).Id, DeliveryChoice.Onsite);
        var changeResult = moved
            ? TrainingSessionPlanningDomainService.ChangeVenue(next.Session, next.Calendar, next.Session.OnlyOccurrenceId(),
                Deliveries.Elsewhere(seats: 2), Deliveries.BurstPipe(), Cancellations.Trainer, PriorityStarts)
            : next.Session.ChangePrice(Price.Create(75m, 21).ShouldBeSuccess());
        changeResult.ShouldBeSuccess();

        (await AcceptAsync(next, Zoe, PriorityStarts, reviewed: reviewed)).ShouldContainError(EnrollmentErrorCodes.OfferChanged);
        next.Session.Occupancy.Total.Should().Be(0);
        var enrollment = (await AcceptAsync(next, Zoe, PriorityStarts)).ShouldBeSuccess();

        enrollment.AgreedPrice.Should().Be(next.Session.Price);
        next.Session.WaitingEntries.Should().BeEmpty();
        next.Session.Occupancy.Onsite.Should().Be(1);
        (await EnrollAsync(next, UserId.Generate(), Opening.AddTicks(-1))).ShouldContainError(TrainingSessionErrorCodes.EnrollmentNotOpen);
    }

    /// <summary>
    /// WAI-05. The room cannot shrink below the seats taken plus the seats held, nor move to a smaller one, nor turn
    /// remote. A larger one gives the next member a seat until the opening.
    /// </summary>
    [Fact]
    public async Task ChangeDelivery_WhileSeatsAreHeld_KeepsAPlaceForEach()
    {
        var earlier = await WaitedForAsync(Zoe, Marc, UserId.Generate());
        var next = Next(seats: 2, delivery: Deliveries.Hybrid(2));
        await ServeAsync(next, earlier, PriorityStarts);
        (await AcceptAsync(next, Zoe, PriorityStarts)).ShouldBeSuccess();

        Result Resize(DeliveryConfiguration delivery)
            => TrainingSessionPlanningDomainService.ChangeDelivery(next.Session, next.Calendar, delivery, PriorityStarts);

        Resize(Deliveries.Hybrid(1)).ShouldContainError(TrainingSessionErrorCodes.CapacityBelowOccupancy);
        TrainingSessionPlanningDomainService.ChangeVenue(next.Session, next.Calendar, next.Session.OnlyOccurrenceId(),
                Deliveries.Elsewhere(seats: 1), Deliveries.BurstPipe(), Cancellations.Trainer, PriorityStarts)
            .ShouldContainError(TrainingSessionErrorCodes.CapacityBelowOccupancy);
        next.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);

        Resize(Deliveries.Hybrid(3)).ShouldBeSuccess();
        await ServeAsync(next, earlier, PriorityStarts.AddDays(1));
        next.Session.WaitingEntries.Select(entry => entry.ExpiresAt).Should().Equal(PriorityStarts.AddDays(7), Opening);
    }

    /// <summary>
    /// WAI-12. The dates may move while a seat is held, and never before the close of enrollment, so a class cannot
    /// start before the opening either.
    /// </summary>
    [Fact]
    public async Task RescheduleBeforeTheOpening_WhileASeatIsHeld_IsRefused()
    {
        var earlier = await WaitedForAsync(Zoe);
        var next = Next();
        await ServeAsync(next, earlier, PriorityStarts);
        var id = next.Session.OnlyOccurrenceId();
        var reviewed = LateOfferRevision.For(next.Session, OfferOf(next, Zoe).Id, DeliveryChoice.Onsite);

        Result MoveTo(DateTimeOffset start) => TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(next.Session, next.Calendar, id,
            OccurrenceSchedule.Create(start, start.AddHours(3)).ShouldBeSuccess(), PriorityStarts);

        MoveTo(Opening.AddDays(-3)).ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosesAfterFirstOccurrence);
        MoveTo(next.Session.FirstScheduledStart!.Value.AddDays(1)).ShouldBeSuccess();

        OfferOf(next, Zoe).ExpiresAt.Should().Be(PriorityStarts.AddDays(7));
        (await AcceptAsync(next, Zoe, PriorityStarts, reviewed: reviewed)).ShouldContainError(EnrollmentErrorCodes.OfferChanged);
    }

    /// <summary>
    /// WAI-14. A seat taken anywhere in the training ends the priority: the seat held before another opening is
    /// free for the next member, and the place in a list still running stays.
    /// </summary>
    [Fact]
    public async Task EndPriority_AMemberWhoGotASeat_ReleasesTheSeatHeldElsewhereAndKeepsTheirPlace()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        var running = Full(start: Opening.AddDays(63));
        await JoinAsync(running, Zoe, Moments.Now.AddDays(1));
        var next = Next(seats: 1);
        await ServeAsync(next, [earlier, running], PriorityStarts);

        EnrollmentDomainService.EndPriority([earlier.Session, running.Session, next.Session], Zoe, PriorityStarts.AddDays(1))
            .ShouldBeSuccess();

        next.Session.WaitingEntries.Should().BeEmpty();
        running.Session.WaitingEntries.Should().ContainSingle().Which.PrioritySpent.Should().BeTrue();
        await ServeAsync(next, [earlier, running], PriorityStarts.AddDays(1));
        next.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Marc);
    }

    /// <summary>
    /// WAI-07, WAI-14. A request outlives a session that begins or is called off, and an offer the member let pass,
    /// an invitation nobody asked for or a request already used does not.
    /// </summary>
    /// <param name="ending">How the session ends for its waiting list.</param>
    [Theory]
    [InlineData("Begun")]
    [InlineData("Canceled")]
    [InlineData("Kept")]
    public async Task WaitingList_WhenTheSessionIsOver_KeepsOnlyTheRequestsStillOwed(string ending)
    {
        var used = UserId.Generate();
        var session = await WaitedForAsync(used, Zoe);
        var now = session.Session.EnrollmentPeriod!.ClosesAt.AddDays(-1);
        var start = session.Session.FirstScheduledStart!.Value;
        EnrollmentDomainService.EndPriority([session.Session], used, now).ShouldBeSuccess();

        switch (ending)
        {
            case "Begun":
                now = start;
                session.Session.InviteAfterClose(UserId.Generate(), DeliveryChoice.Onsite, start.AddHours(-1))
                    .ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
                session.Session.ExpireOffers(now).ShouldBeSuccess();
                break;
            case "Canceled":
                TrainingSessionPlanningDomainService.Cancel(session.Session, session.Calendar, Cancellations.ByTheTrainer(now)).ShouldBeSuccess();
                break;
            default:
                TrainingSessionPlanningDomainService.WithdrawTraining(session.Session, session.Calendar, TrainingWithdrawal.Final, now)
                    .ShouldBeSuccess();
                session.Session.KeptForItsParticipants.Should().BeTrue();
                break;
        }

        var kept = session.Session.WaitingEntries.Should().ContainSingle().Which;
        kept.Member.Should().Be(Zoe);
        kept.PriorityEndsAt.Should().Be(start.AddMonths(12));
        session.Session.LeaveWaitingList(Zoe, kept.Id, now.AddDays(1)).ShouldBeSuccess();
        session.Session.WaitingEntries.Should().BeEmpty();
        session.Session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().BeEmpty();
    }

    /// <summary>
    /// WAI-14. An ordinary offer still open when the session is called off, or cut short by its close, was no seat:
    /// the member keeps their request. One they let pass is over, however late the worker is.
    /// </summary>
    /// <param name="hoursAfterTheDeadline">When the session is canceled.</param>
    /// <param name="kept">Whether the request survives.</param>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    public async Task Cancel_AroundTheDeadlineOfAnOffer_KeepsOnlyARequestStillOpen(int hoursAfterTheDeadline, bool kept)
    {
        var session = await WaitedForAsync(Zoe);
        TrainingSessionPlanningDomainService.ChangeDelivery(session.Session, session.Calendar, Deliveries.Onsite(3), Moments.Now.AddHours(1))
            .ShouldBeSuccess();
        var canceledAt = session.Session.WaitingEntries.Single().ExpiresAt!.Value.AddHours(hoursAfterTheDeadline);

        TrainingSessionPlanningDomainService.Cancel(session.Session, session.Calendar, Cancellations.ByTheTrainer(canceledAt)).ShouldBeSuccess();

        session.Session.WaitingEntries.Should().HaveCount(kept ? 1 : 0);
    }

    /// <summary>
    /// ENR-61, WAI-14. A member invited after the close keeps the rank of the request they made. Somebody the trainer
    /// invited on their own initiative asked for nothing and has none.
    /// </summary>
    [Fact]
    public async Task InviteAfterClose_KeepsTheRequestOfWhoeverMadeOne()
    {
        var session = await Priorities.WaitedForAsync(Training, Deliveries.Hybrid(2), Zoe);
        var asked = session.Session.WaitingEntries.Single().RequestedAt;
        TrainingSessionPlanningDomainService.ChangeDelivery(session.Session, session.Calendar, Deliveries.Hybrid(3),
            session.Session.EnrollmentPeriod!.ClosesAt).ShouldBeSuccess();
        var invited = session.Session.EnrollmentPeriod!.ClosesAt.AddHours(1);
        session.Session.InviteAfterClose(null, DeliveryChoice.Onsite, invited).ShouldBeSuccess();
        session.Session.InviteAfterClose(Marc, DeliveryChoice.Remote, invited).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.Cancel(session.Session, session.Calendar, Cancellations.ByTheTrainer(invited)).ShouldBeSuccess();

        var kept = session.Session.WaitingEntries.Should().ContainSingle().Which;
        kept.Member.Should().Be(Zoe);
        kept.RequestedAt.Should().Be(asked);
    }

    /// <summary>
    /// WAI-14. A member who took a seat in the training has no priority left, and keeps their place in the list still
    /// running. An invitation after its close does not give the priority back, even if the session is then canceled.
    /// </summary>
    [Fact]
    public async Task InviteAfterClose_AMemberWhosePriorityWasUsed_NeverGivesItBack()
    {
        var running = Priorities.Full(Training, Opening.AddDays(63), Deliveries.Hybrid(2));
        await JoinAsync(running, Zoe, Moments.Now);
        EnrollmentDomainService.EndPriority([running.Session], Zoe, PriorityStarts.AddDays(1)).ShouldBeSuccess();
        var close = running.Session.EnrollmentPeriod!.ClosesAt;
        TrainingSessionPlanningDomainService.ChangeDelivery(running.Session, running.Calendar, Deliveries.Hybrid(3), close).ShouldBeSuccess();

        running.Session.InviteAfterClose(null, DeliveryChoice.Onsite, close.AddHours(1)).ShouldBeSuccess();
        running.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
        TrainingSessionPlanningDomainService.Cancel(running.Session, running.Calendar, Cancellations.ByTheTrainer(close.AddHours(2))).ShouldBeSuccess();

        running.Session.WaitingEntries.Should().BeEmpty();
    }

    /// <summary>
    /// WAI-01. The priority is for a seat in the room: a remote session gives none and uses none. Nor does a session
    /// kept for its participants, whose places nobody waits for any more.
    /// </summary>
    [Fact]
    public async Task OfferPrioritySeats_ASessionWithoutARoomOrClosedToNewcomers_ServesNobody()
    {
        var earlier = await WaitedForAsync(Zoe, Marc);
        (await ServeAsync(Next(delivery: Deliveries.Remote()), earlier, PriorityStarts)).Should().BeEmpty();
        var next = Next(seats: 3);
        await ServeAsync(next, earlier, PriorityStarts);
        var guest = (await AcceptAsync(next, Marc, PriorityStarts)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.WithdrawTraining(next.Session, next.Calendar, TrainingWithdrawal.Final, PriorityStarts)
            .ShouldBeSuccess();

        guest.Status.Should().Be(EnrollmentStatus.Confirmed);
        var kept = next.Session.WaitingEntries.Should().ContainSingle("the transfer ends the held seat, not the request").Which;
        (kept.Member, kept.ExpiresAt).Should().Be((Zoe, null));
        (await ServeAsync(next, earlier, PriorityStarts)).Should().BeEmpty();
        var transferred = Next();
        await ServeAsync(transferred, next, PriorityStarts);
        transferred.Session.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(Zoe);
    }

    private static WaitingEntry OfferOf(PlannedSession session, UserId member)
        => session.Session.WaitingEntries.Single(entry => entry.Member == member);

    private static Task<PlannedSession> WaitedForAsync(params UserId[] members) => Priorities.WaitedForAsync(Training, members);

    private static PlannedSession Full(DateTimeOffset start) => Priorities.Full(Training, start);

    private static PlannedSession Next(int seats = 10, DateTimeOffset? opening = null, DateTimeOffset? published = null,
        DeliveryConfiguration? delivery = null)
        => Priorities.Next(Training, seats, opening, published, delivery);

    private static Task JoinAsync(PlannedSession session, UserId member, DateTimeOffset now) => Priorities.JoinAsync(session, member, now);

    private static Task<IReadOnlyCollection<UserId>> ServeAsync(PlannedSession session, PlannedSession other, DateTimeOffset now)
        => Priorities.ServeAsync(session, now, other);

    private static Task<IReadOnlyCollection<UserId>> ServeAsync(PlannedSession session, PlannedSession[] others, DateTimeOffset now)
        => Priorities.ServeAsync(session, now, others);

    private static Task<Result<Enrollment>> EnrollAsync(PlannedSession session, UserId member, DateTimeOffset now)
        => EnrollmentDomainService.EnrollAsync(session.Session, EnrollmentId.Generate(), member, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), now);

    private static Task<Result<Enrollment>> AcceptAsync(PlannedSession session, UserId member, DateTimeOffset now,
        LateOfferRevision? reviewed = null, IReadOnlyList<OccurrenceSchedule>? commitments = null)
    {
        var offer = OfferOf(session, member).Id;
        return EnrollmentDomainService.EnrollAsync(session.Session, EnrollmentId.Generate(), member, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), now, offerId: offer, commitments: commitments,
            reviewedOffer: reviewed ?? LateOfferRevision.For(session.Session, offer, DeliveryChoice.Onsite));
    }
}
