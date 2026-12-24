using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>Whole-session reservations, including the five scenarios in ADR 0172.</summary>
public sealed class WaitingListTests
{
    private static readonly UserId First = UserId.Create(Guid.NewGuid());
    private static readonly UserId Second = UserId.Create(Guid.NewGuid());

    /// <summary>Neither a pending offer nor a remote seat changes until the trip is accepted.</summary>
    [Fact]
    public async Task ShortTrip_LeavesOfferAndRemoteSeatIntactUntilAcknowledged()
    {
        var (session, participant, _) = await FullSessionAsync();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var offer = session.WaitingEntries.Single(entry => entry.Member == First);
        var day = session.Occurrences.MaxBy(item => item.Schedule.StartsAt)!;
        var end = day.Schedule.StartsAt.AddMinutes(-15);
        var earlier = MemberAppointment.Create(OccurrenceSchedule.Create(end.AddHours(-1), end).ShouldBeSuccess(),
            Deliveries.Location("Another street")).ShouldBeSuccess();
        session.ClearDomainEvents();

        Task<Result<Enrollment>> AcceptAsync(string? acknowledgment) => EnrollmentDomainService.EnrollAsync(
            session, EnrollmentId.Generate(), First, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now,
            offerId: offer.Id, appointments: [earlier],
            travelAcknowledgment: TravelAcknowledgment.TryFrom(acknowledgment, out var accepted) ? accepted : null);

        var warning = (await AcceptAsync(null)).ShouldBeFailure().Single();
        warning.ErrorCode.Should().Be(TrainingSessionErrorCodes.TravelWarning);
        session.WaitingEntries.Should().Contain(offer);
        session.DomainEvents.Should().BeEmpty();
        var member = (await AcceptAsync(warning.Acknowledgment)).ShouldBeSuccess();
        EnrollmentDomainService.ChangeSeat(session, member, day.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        session.ClearDomainEvents();
        member.ClearDomainEvents();

        var changeResult = EnrollmentDomainService.ChangeSeat(session, member, day.Id, DeliveryChoice.Onsite, Moments.Now, [earlier]);

        changeResult.ShouldContainError(TrainingSessionErrorCodes.TravelWarning);
        member.SeatChanges.Should().ContainSingle();
        member.DomainEvents.Should().BeEmpty();
        session.DomainEvents.Should().BeEmpty();
        day.Occupancy.Remote.Should().Be(1);
    }

    /// <summary>AC-WAI-01. The first free day alone does not make a whole-session seat.</summary>
    [Fact]
    public async Task ChangeSeat_WhenEveryDayHasRoom_OffersOnlyTheFirstMember()
    {
        var (session, participant, _) = await FullSessionAsync();
        var days = session.Occurrences.OrderBy(item => item.Schedule.StartsAt).ToArray();
        await JoinAsync(session, First);
        session.WaitingEntries.Should().HaveCount(2);

        EnrollmentDomainService.ChangeSeat(session, participant, days[0].Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldBeSuccess();
        session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().BeEmpty();

        EnrollmentDomainService.ChangeSeat(session, participant, days[1].Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldBeSuccess();
        session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().ContainSingle().Which.Member.Should().Be(First);
        session.WaitingEntries.Single(entry => entry.Member == Second).ExpiresAt.Should().BeNull();
    }

    /// <summary>AC-WAI-02. Both boundaries are exclusive, even with a delayed worker.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ExpireOffers_AtOrAfterThreeDays_NeverExtendsEnrollment(int delay)
    {
        var (session, participant, _) = await FullSessionAsync();
        var close = session.EnrollmentPeriod!.ClosesAt;
        var expires = close.AddHours(-6);
        EnrollmentDomainService.Withdraw(session, participant, close.AddHours(-78)).ShouldBeSuccess();
        var offer = session.WaitingEntries.Single(entry => entry.Member == First);
        offer.ExpiresAt.Should().Be(expires);

        (await EnrollAsync(session, First, expires, offer.Id)).ShouldContainError(TrainingSessionErrorCodes.OfferExpired);
        (await EnrollAsync(session, NewMember(), expires)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        session.ExpireOffers(expires.AddHours(delay)).ShouldBeSuccess();
        var next = session.WaitingEntries.Should().ContainSingle().Which;
        next.Member.Should().Be(Second);
        next.ExpiresAt.Should().Be(close);
        (await EnrollAsync(session, Second, close, next.Id)).ShouldContainError(TrainingSessionErrorCodes.OfferExpired);
    }

    /// <summary>
    /// AC-WAI-09. Zoé holds the released seat for three days, Marc after her for three more, and only then
    /// is it open to everybody.
    /// </summary>
    [Fact]
    public async Task ExpireOffers_SilentThenDeclined_OpensTheSeatToEverybodyAfterTwoTurns()
    {
        var (session, participant, _) = await FullSessionAsync();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var zoe = session.WaitingEntries.Single(entry => entry.Member == First);
        zoe.ExpiresAt.Should().Be(Moments.Now.AddDays(3));

        session.ExpireOffers(Moments.Now.AddDays(3)).ShouldBeSuccess();
        var marc = session.WaitingEntries.Should().ContainSingle("Zoé let her turn pass").Which;
        marc.Member.Should().Be(Second);
        marc.ExpiresAt.Should().Be(Moments.Now.AddDays(6));
        var declined = Moments.Now.AddDays(4);
        (await EnrollAsync(session, NewMember(), declined)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);

        session.LeaveWaitingList(Second, marc.Id, declined).ShouldBeSuccess();

        session.WaitingEntries.Should().BeEmpty();
        (await EnrollAsync(session, NewMember(), declined)).ShouldBeSuccess();
    }

    /// <summary>
    /// WAI-15. An ordinary offer can be accepted until just before seventy-two hours have elapsed, and not
    /// at that instant or after it, whatever the worker has done.
    /// </summary>
    /// <param name="ticks">How far from the deadline the member answers.</param>
    /// <param name="accepted">Whether the seat is theirs.</param>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public async Task EnrollAsync_AroundTheThirdDayOfAnOffer_IsTakenOnlyBeforeIt(int ticks, bool accepted)
    {
        var (session, participant, _) = await FullSessionAsync();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var offer = session.WaitingEntries.Single(entry => entry.Member == First);

        var result = await EnrollAsync(session, First, Moments.Now.AddHours(72).AddTicks(ticks), offer.Id);

        if (accepted)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldContainError(TrainingSessionErrorCodes.OfferExpired);
        }
    }

    /// <summary>
    /// WAI-07, WAI-15. An offer the close ends keeps its member's place in the list, and one made even a
    /// tick too early for that runs out its three days and does not. Exactly three days before the close,
    /// both deadlines are one instant and the place is kept.
    /// </summary>
    /// <param name="ticks">How far from three days before the close the seat is released.</param>
    /// <param name="keptPlace">Whether the member is still first after the close.</param>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public async Task ExpireOffers_AroundThreeDaysBeforeTheClose_KeepsThePlaceOnlyOfAnOfferTheCloseEnds(int ticks, bool keptPlace)
    {
        var (session, participant, calendar) = await FullSessionAsync();
        (await EnrollAsync(session, NewMember(), Moments.Now, remote: true)).ShouldBeSuccess();
        var close = session.EnrollmentPeriod!.ClosesAt;
        var released = close.AddDays(-3).AddTicks(ticks);
        EnrollmentDomainService.Withdraw(session, participant, released).ShouldBeSuccess();
        session.WaitingEntries.Single(entry => entry.Member == First).ExpiresAt
            .Should().Be(keptPlace ? close : close.AddTicks(-1));

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, close).ShouldBeSuccess();
        session.ExpireOffers(close).ShouldBeSuccess();
        session.InviteAfterClose(null, DeliveryChoice.Onsite, close).ShouldBeSuccess();

        var invited = session.WaitingEntries.Single(entry => entry.ExpiresAt > close);
        invited.Member.Should().Be(keptPlace ? First : Second);
        invited.ExpiresAt.Should().Be(close.AddHours(24), "an invitation sent after the close keeps its own deadline (ENR-61)");
    }

    /// <summary>
    /// WAI-15. Three days are seventy-two elapsed hours: an offer made on Saturday at 10:00 in Brussels ends
    /// on Tuesday at 11:00, because the clocks went forward on Sunday.
    /// </summary>
    [Fact]
    public async Task Withdraw_BeforeTheClocksChange_HoldsTheSeatForSeventyTwoElapsedHours()
    {
        var (session, calendar) = Sessions.ReadyDraft(Deliveries.Hybrid(onsiteSeats: 2), schedule: Moments.ScheduleIn(days: 40));
        session.ChangeEnrollmentPeriod(
            EnrollmentPeriod.Create(Moments.Now.AddDays(-7), Moments.Now.AddDays(35)).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        var participant = (await EnrollAsync(session, NewMember(), Moments.Now)).ShouldBeSuccess();
        (await EnrollAsync(session, NewMember(), Moments.Now)).ShouldBeSuccess();
        await JoinAsync(session, First);

        EnrollmentDomainService.Withdraw(session, participant, new DateTimeOffset(2027, 3, 27, 10, 0, 0, TimeSpan.FromHours(1)))
            .ShouldBeSuccess();

        session.WaitingEntries.Single().ExpiresAt
            .Should().Be(new DateTimeOffset(2027, 3, 30, 11, 0, 0, TimeSpan.FromHours(2)));
    }

    /// <summary>AC-WAI-03. Only the remaining participant counts toward the minimum of two.</summary>
    [Fact]
    public async Task SettleEnrollment_OneParticipantAndOneOffer_CancelsAndEndsWaiting()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var participant = (await EnrollAsync(session, NewMember(), Moments.Now)).ShouldBeSuccess();
        (await EnrollAsync(session, NewMember(), Moments.Now)).ShouldBeSuccess();
        await JoinAsync(session, First);
        var close = session.EnrollmentPeriod!.ClosesAt;
        EnrollmentDomainService.Withdraw(session, participant, close.AddHours(-1)).ShouldBeSuccess();

        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, close).ShouldBeSuccess();
        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.ExpireOffers(close.AddHours(1)).ShouldBeSuccess();
        var request = session.WaitingEntries.Should().ContainSingle("the close cut the offer short, not the request (WAI-14)").Which;
        request.ExpiresAt.Should().BeNull();
        request.PriorityEndsAt.Should().Be(session.FirstScheduledStart!.Value.AddMonths(12));
    }

    /// <summary>AC-WAI-04. Neither an ordinary enrollment nor a move can consume the reservation.</summary>
    [Fact]
    public async Task EnrollAsync_ReservedSeat_OnlyTheInvitedMemberCanAcceptOnce()
    {
        var (session, participant, _) = await FullSessionAsync();
        var remote = (await EnrollAsync(session, NewMember(), Moments.Now, remote: true)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var id = session.WaitingEntries.Single(entry => entry.Member == First).Id;

        (await EnrollAsync(session, NewMember(), Moments.Now)).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        EnrollmentDomainService.ChangeSeat(session, remote, session.Occurrences.First().Id, DeliveryChoice.Onsite, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        (await EnrollAsync(session, Second, Moments.Now, id)).ShouldContainError(ErrorCodes.NotFound);
        var enrollment = (await EnrollAsync(session, First, Moments.Now, id)).ShouldBeSuccess();
        enrollment.AgreedPrice.Should().Be(session.Price);
        (await EnrollAsync(session, First, Moments.Now, id)).ShouldContainError(ErrorCodes.NotFound);
        session.Occurrences.Should().OnlyContain(item => item.Occupancy.Onsite == 2);
    }

    /// <summary>An overlap on the second day changes neither the reservation nor the seat count.</summary>
    [Fact]
    public async Task EnrollAsync_ConflictAtAcceptance_PreservesTheOriginalDeadline()
    {
        var (session, participant, _) = await FullSessionAsync();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var offer = session.WaitingEntries.Single(entry => entry.Member == First);
        var deadline = offer.ExpiresAt;
        var last = session.Occurrences.MaxBy(day => day.Schedule.StartsAt)!.Schedule;
        session.ClearDomainEvents();

        Task<Result<Enrollment>> AcceptAsync(UserId member) => EnrollmentDomainService.EnrollAsync(
            session, EnrollmentId.Generate(), member, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now,
            offerId: offer.Id, commitments: [last]);

        (await AcceptAsync(Second)).ShouldContainError(ErrorCodes.NotFound);
        (await AcceptAsync(First)).ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        session.WaitingEntries.Single(entry => entry.Id == offer.Id).ExpiresAt.Should().Be(deadline);
        session.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 1);
        session.DomainEvents.Should().BeEmpty();
        (await EnrollAsync(session, First, Moments.Now, offer.Id)).ShouldBeSuccess();
    }

    /// <summary>AC-WAI-05. A remote enrollment releases the offer and invalidates its link.</summary>
    [Fact]
    public async Task EnrollAsync_RemoteInstead_OffersTheNextMember()
    {
        var (session, participant, _) = await FullSessionAsync();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var id = session.WaitingEntries.Single(entry => entry.Member == First).Id;

        (await EnrollAsync(session, First, Moments.Now, remote: true)).ShouldBeSuccess();
        (await EnrollAsync(session, First, Moments.Now, id)).ShouldContainError(ErrorCodes.NotFound);
        var next = session.WaitingEntries.Should().ContainSingle().Which;
        next.Member.Should().Be(Second);
        next.ExpiresAt.Should().Be(Moments.Now.AddDays(3));
    }

    /// <summary>Rejoining goes to the back, and increasing capacity reserves each new seat.</summary>
    [Fact]
    public async Task ChangeDelivery_MoreSeats_ReservesEachAndProtectsAgainstReduction()
    {
        var (session, _, calendar) = await FullSessionAsync();
        var old = session.WaitingEntries.Single(entry => entry.Member == First).Id;
        session.LeaveWaitingList(First, old, Moments.Now).ShouldBeSuccess();
        await JoinAsync(session, First);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(onsiteSeats: 4), Moments.Now).ShouldBeSuccess();

        session.DomainEvents.OfType<SeatOfferedDomainEvent>().Select(item => item.Member).Should().Equal(Second, First);
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Hybrid(onsiteSeats: 3), Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.CapacityBelowOccupancy);
        session.LeaveWaitingList(First, old, Moments.Now).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>Only confirmed teaching releases the candidate's onsite offer to the next member.</summary>
    [Fact]
    public async Task AnswerReplacement_ConfirmedColleagueReleasesTheirWaitingPlace()
    {
        var (session, participant, calendar) = await FullSessionAsync();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var candidate = TrainerCalendar.OpenFor(TrainerId.Generate());
        TrainingSessionPlanningDomainService.ProposeReplacement(session, candidate, NewMember(),
            [session.Occurrences.First().Id], Moments.Now).ShouldBeSuccess();
        session.WaitingEntries.Single(item => item.Member == First).ExpiresAt.Should().NotBeNull();

        TrainingSessionPlanningDomainService.AnswerReplacement(session, candidate, session.Replacements.Single().Id,
            true, true, new Dictionary<TrainerId, TrainerCalendar> { [calendar.Id] = calendar }, Moments.Now, First)
            .ShouldBeSuccess();

        var next = session.WaitingEntries.Should().ContainSingle().Which;
        next.Member.Should().Be(Second);
        next.ExpiresAt.Should().Be(Moments.Now.AddDays(3));
    }

    /// <summary>
    /// A withdrawal beside a day postponed without a new date gives the seat back on every day, the
    /// postponed one included. The first waiting member is invited while enrollment is open; past the
    /// former start the close has passed, and nobody is (ENR-10, ENR-12, #309).
    /// </summary>
    /// <param name="pastTheFormerStart">Whether the participant withdraws once the postponed day's former slot has begun.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Withdraw_BesideAPostponedDay_OffersTheSeatOnlyWhileEnrollmentIsOpen(bool pastTheFormerStart)
    {
        var (session, participant, calendar) = await FullSessionAsync();
        var postponed = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, postponed.Id, Moments.Now).ShouldBeSuccess();
        var departure = pastTheFormerStart ? postponed.Schedule.StartsAt.AddHours(1) : Moments.Now.AddHours(1);
        session.ClearDomainEvents();

        EnrollmentDomainService.Withdraw(session, participant, departure).ShouldBeSuccess();

        session.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 1);
        if (pastTheFormerStart)
        {
            session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().BeEmpty();
            session.WaitingEntries.Select(entry => entry.Member).Should().Equal(First, Second);
            session.WaitingEntries.Should().OnlyContain(entry => entry.ExpiresAt == null);
        }
        else
        {
            session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().ContainSingle().Which.Member.Should().Be(First);
            session.WaitingEntries.Single(entry => entry.Member == Second).ExpiresAt.Should().BeNull();
        }
    }

    /// <summary>AC-ENR-56. Waiting priority survives both settlement paths, without reviving an old link.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InviteAfterClose_WithdrawalPreservesPriorityAndRequiresConsent(bool workerFirst)
    {
        var (session, participant, calendar) = await FullSessionAsync();
        var now = session.EnrollmentPeriod!.ClosesAt.AddHours(1);
        var old = session.WaitingEntries.Single(item => item.Member == First).Id;
        if (workerFirst)
        {
            TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, now).ShouldBeSuccess();
        }

        EnrollmentDomainService.Withdraw(session, participant, now).ShouldBeSuccess();
        session.ClearDomainEvents();
        session.InviteAfterClose(Second, DeliveryChoice.Onsite, now).ShouldContainError(TrainingSessionErrorCodes.WaitingPriority);
        session.LateApprovals.Should().BeEmpty();
        session.DomainEvents.Should().BeEmpty();
        session.InviteAfterClose(null, DeliveryChoice.Onsite, now).ShouldBeSuccess();

        var approval = session.LateApprovals.Should().ContainSingle().Which;
        approval.ApprovedBy.Should().Be(session.TrainerId);
        approval.ApprovedAt.Should().Be(now);
        session.WaitingEntries.Single(entry => entry.Id == approval.OfferId).Member.Should().Be(First);
        approval.OfferId.Should().NotBe(old);
        session.EnrollmentSettled.Should().BeTrue();
        session.Occupancy.Total.Should().Be(1);
        session.InviteAfterClose(null, DeliveryChoice.Onsite, now).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
        (await EnrollAsync(session, NewMember(), now)).ShouldContainError(TrainingSessionErrorCodes.EnrollmentClosed);
        (await EnrollAsync(session, First, now, old)).ShouldContainError(ErrorCodes.NotFound);
        (await EnrollAsync(session, Second, now, approval.OfferId)).ShouldContainError(ErrorCodes.NotFound);
        session.ClearDomainEvents();

        Task<Result<Enrollment>> ClaimAsync(bool verified = true, bool refused = false, bool conflict = false)
            => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), First, null,
                DeliveryChoice.Onsite, new ParticipantVerifications(verified), new EnrollmentQuestions(wasRefused: refused),
                now, offerId: approval.OfferId, reviewedOffer: LateOfferRevision.For(session, approval),
                commitments: conflict ? [session.Occurrences.MaxBy(day => day.Schedule.StartsAt)!.Schedule] : []);

        (await ClaimAsync(verified: false)).ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);
        (await ClaimAsync(refused: true)).ShouldContainError(EnrollmentErrorCodes.RefusedByTheTrainer);
        (await ClaimAsync(conflict: true)).ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        session.DomainEvents.Should().BeEmpty();
        approval.AcceptedAt.Should().BeNull();
        session.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 1);

        (await EnrollAsync(session, First, now.AddMinutes(1), approval.OfferId)).ShouldBeSuccess();
        approval.AcceptedAt.Should().Be(now.AddMinutes(1));
        session.Occurrences.Should().OnlyContain(day => day.Occupancy.Onsite == 2);
        (await ClaimAsync()).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>A regular offer cut short at closing keeps its position and loses its old link.</summary>
    [Fact]
    public async Task InviteAfterClose_OfferEndingAtCloseKeepsPriorityUntilDeclined()
    {
        var (session, participant, calendar) = await FullSessionAsync();
        (await EnrollAsync(session, NewMember(), Moments.Now, remote: true)).ShouldBeSuccess();
        var close = session.EnrollmentPeriod!.ClosesAt;
        EnrollmentDomainService.Withdraw(session, participant, close.AddHours(-1)).ShouldBeSuccess();
        var former = session.WaitingEntries.Single(item => item.Member == First);
        former.ExpiresAt.Should().Be(close);
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, close).ShouldBeSuccess();
        session.ExpireOffers(close).ShouldBeSuccess();
        (await EnrollAsync(session, First, close, former.Id)).ShouldContainError(TrainingSessionErrorCodes.OfferExpired);

        session.InviteAfterClose(null, DeliveryChoice.Onsite, close).ShouldBeSuccess();
        var offer = session.WaitingEntries.Single(item => item.Member == First);
        offer.Id.Should().NotBe(former.Id);
        session.ClearDomainEvents();
        session.LeaveWaitingList(First, offer.Id, close).ShouldBeSuccess();
        session.DomainEvents.Should().ContainSingle("the next member is invited, never served").Which.Should().BeOfType<SeatOfferDeclinedDomainEvent>();
        session.WaitingEntries.Single().Member.Should().Be(Second);
        session.WaitingEntries.Single().ExpiresAt.Should().BeNull();
        session.InviteAfterClose(NewMember(), DeliveryChoice.Onsite, close)
            .ShouldContainError(TrainingSessionErrorCodes.WaitingPriority);
        session.InviteAfterClose(null, DeliveryChoice.Onsite, close).ShouldBeSuccess();
        session.WaitingEntries.Single().ExpiresAt.Should().NotBeNull();
    }

    /// <summary>A second invitation says so, whether or not the first one holds the last seat.</summary>
    [Theory]
    [InlineData("Onsite")]
    [InlineData("Remote")]
    public async Task InviteAfterClose_AMemberAlreadyInvited_IsNamedAsSuch(string seat)
    {
        var (session, participant, _) = await FullSessionAsync();
        var now = session.EnrollmentPeriod!.ClosesAt;
        EnrollmentDomainService.Withdraw(session, participant, now).ShouldBeSuccess();
        session.InviteAfterClose(null, DeliveryChoice.Onsite, now).ShouldBeSuccess();
        var member = NewMember();
        session.InviteAfterClose(member, DeliveryChoice.Remote, now).ShouldBeSuccess();
        session.ClearDomainEvents();

        foreach (var invited in new[] { First, member })
        {
            session.InviteAfterClose(invited, DeliveryChoice.Create(seat).ShouldBeSuccess(), now)
                .ShouldContainError(TrainingSessionErrorCodes.AlreadyInvited);
        }

        session.LateApprovals.Should().HaveCount(2);
        session.DomainEvents.Should().BeEmpty();
        session.InviteAfterClose(member, DeliveryChoice.Remote, now.AddHours(24)).ShouldBeSuccess();
    }

    /// <summary>The minimum is never reached through invitations. Cancellation is final.</summary>
    [Fact]
    public void InviteAfterClose_BelowMinimumRefusesBeforeAndAfterSettlement()
    {
        var (session, calendar) = Sessions.Published();
        var now = session.EnrollmentPeriod!.ClosesAt;
        session.InviteAfterClose(First, DeliveryChoice.Onsite, now)
            .ShouldContainError(TrainingSessionErrorCodes.LateAdmissionUnavailable);
        session.EnrollmentSettled.Should().BeFalse();
        TrainingSessionPlanningDomainService.SettleEnrollment(session, calendar, now).ShouldBeSuccess();
        session.InviteAfterClose(First, DeliveryChoice.Onsite, now).ShouldContainError(TrainingSessionErrorCodes.Canceled);
        session.Status.Should().Be(TrainingSessionStatus.Canceled);
        session.LateApprovals.Should().BeEmpty();
    }

    /// <summary>Neither a pending reservation nor a delayed expiry check extends either deadline.</summary>
    [Fact]
    public async Task InviteAfterClose_OnlyTheOfferedSeatIsTakenBeforeTheFirstStart()
    {
        var (session, _, _) = await FullSessionAsync();
        var close = session.EnrollmentPeriod!.ClosesAt;
        var start = session.FirstScheduledStart!.Value;
        var member = NewMember();
        session.InviteAfterClose(member, DeliveryChoice.Remote, Moments.Now)
            .ShouldContainError(TrainingSessionErrorCodes.LateAdmissionUnavailable);
        session.InviteAfterClose(member, DeliveryChoice.Remote, close).ShouldBeSuccess();
        var firstOffer = session.LateApprovals.Single().OfferId;
        (await EnrollAsync(session, member, close.AddHours(24), firstOffer))
            .ShouldContainError(TrainingSessionErrorCodes.OfferExpired);

        session.InviteAfterClose(member, DeliveryChoice.Remote, start.AddHours(-1)).ShouldBeSuccess();
        var offer = session.WaitingEntries.Single(entry => entry.Member == member);
        offer.ExpiresAt.Should().Be(start);
        (await EnrollAsync(session, member, start, offer.Id)).ShouldContainError(TrainingSessionErrorCodes.OfferExpired);
        session.InviteAfterClose(NewMember(), DeliveryChoice.Remote, start)
            .ShouldContainError(TrainingSessionErrorCodes.LateAdmissionUnavailable);
        session.Occupancy.Remote.Should().Be(0);
        (await EnrollAsync(session, member, start.AddTicks(-1), offer.Id)).ShouldBeSuccess().Seat.Should().Be(DeliveryChoice.Remote);
        session.Occurrences.Should().OnlyContain(day => day.Occupancy.Remote == 1 && day.Occupancy.Onsite == 2);
    }

    private static UserId NewMember() => UserId.Create(Guid.NewGuid());

    private static async Task<(TrainingSession Session, Enrollment Participant, TrainerCalendar Calendar)> FullSessionAsync()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var participant = (await EnrollAsync(session, NewMember(), Moments.Now)).ShouldBeSuccess();
        (await EnrollAsync(session, NewMember(), Moments.Now)).ShouldBeSuccess();
        await JoinAsync(session, First);
        await JoinAsync(session, Second);
        return (session, participant, calendar);
    }

    private static async Task JoinAsync(TrainingSession session, UserId member)
        => (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();

    private static Task<Result<Enrollment>> EnrollAsync(
        TrainingSession session, UserId member, DateTimeOffset now, WaitingEntryId? id = null, bool remote = false)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), member, null,
            remote ? DeliveryChoice.Remote : DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), now, offerId: id,
            reviewedOffer: session.LateApprovals.SingleOrDefault(item => item.OfferId == id) is { } approval
                ? LateOfferRevision.For(session, approval) : null);

    /// <summary>Each eligibility rule is checked before mutation, including the refusal in this session.</summary>
    [Fact]
    public async Task JoinWaitingListAsync_IneligibleMember_LeavesTheQueueUnchanged()
    {
        var (session, _, _) = await FullSessionAsync();
        session.ClearDomainEvents();
        var member = NewMember();
        (await EnrollmentDomainService.JoinWaitingListAsync(session, member, session.TrainerId,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now))
            .ShouldContainError(EnrollmentErrorCodes.OwnSession);
        (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
            new ParticipantVerifications(verified: false), new EnrollmentQuestions(), Moments.Now))
            .ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);
        (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
            new ParticipantVerifications(), new EnrollmentQuestions(holdsASeat: true), Moments.Now))
            .ShouldContainError(EnrollmentErrorCodes.AlreadyEnrolled);
        (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
            new ParticipantVerifications(), new EnrollmentQuestions(wasRefused: true), Moments.Now))
            .ShouldContainError(EnrollmentErrorCodes.RefusedByTheTrainer);
        session.WaitingEntries.Should().HaveCount(2);
        session.DomainEvents.Should().BeEmpty();
    }

    /// <summary>Different representations of the same schedule preserve consent. Changed terms invalidate it.</summary>
    [Fact]
    public void LateOfferRevision_ComparesTheDisplayedTermsOfOneInvitation()
    {
        var id = WaitingEntryId.Generate();
        var start = Moments.Now;
        var end = start.AddHours(1);
        var later = start.AddDays(1);
        var offset = TimeSpan.FromHours(2);
        var revision = LateOfferRevision.For(id, false, 50m, [(start, end, false, null, null), (later, later.AddHours(1), false, null, null)]);
        var reordered = LateOfferRevision.For(id, false, 50.00m,
            [(later, later.AddHours(1), false, null, null), (start.ToOffset(offset), end.ToOffset(offset), false, null, null)]);
        reordered.Should().Be(revision);
        LateOfferRevision.TryFrom(revision.Reference, out var parsed).Should().BeTrue();
        parsed.Should().Be(revision);
        LateOfferRevision.TryFrom(new string('Z', 64), out var invalid).Should().BeFalse();
        invalid.Should().BeNull();

        (DateTimeOffset, DateTimeOffset, bool, string?, string?) next = (later, later.AddHours(1), false, null, null);
        var dates = new[] { (start, end, false, null, null), next };
        LateOfferRevision.For(WaitingEntryId.Generate(), false, 50m, dates).Should().NotBe(revision);
        LateOfferRevision.For(id, true, 50m, dates).Should().NotBe(revision);
        LateOfferRevision.For(id, false, 51m, dates).Should().NotBe(revision);
        LateOfferRevision.For(id, false, 50m, [(start, end, true, null, null), next]).Should().NotBe(revision);
        LateOfferRevision.For(id, false, 50m, [(start, end, false, null, "Brussels"), next]).Should().NotBe(revision);
        LateOfferRevision.For(id, false, 50m, [(start, end, false, "Annex", "Brussels"), next])
            .Should().NotBe(LateOfferRevision.For(id, false, 50m, [(start, end, false, null, "Brussels"), next]));
        var placed = LateOfferRevision.For(id, false, 50m, dates, "Annex", "Brussels");
        LateOfferRevision.For(id, false, 50m, dates, "Hall", "Brussels").Should().NotBe(placed);
        LateOfferRevision.For(id, false, 50m, dates, "Annex", "Namur").Should().NotBe(placed);
    }

    /// <summary>A move on the second date needs fresh consent even when there is no calendar conflict.</summary>
    [Fact]
    public async Task InviteAfterClose_MovedSecondDateRequiresFreshConsent()
    {
        var (session, participant, calendar) = await FullSessionAsync();
        var now = session.EnrollmentPeriod!.ClosesAt.AddHours(1);
        EnrollmentDomainService.Withdraw(session, participant, now).ShouldBeSuccess();
        session.InviteAfterClose(null, DeliveryChoice.Onsite, now).ShouldBeSuccess();
        var offer = session.LateApprovals.Single().OfferId;
        var previous = LateOfferRevision.For(session, session.LateApprovals.Single());
        var day = session.Occurrences.MaxBy(item => item.Schedule.StartsAt)!;
        var moved = OccurrenceSchedule.Create(day.Schedule.StartsAt.AddDays(1), day.Schedule.EndsAt.AddDays(1)).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, day.Id, moved,
            RescheduleReason.Unforeseen, Cancellations.Trainer, now.AddMinutes(1)).ShouldBeSuccess();
        session.ClearDomainEvents();

        Task<Result<Enrollment>> ClaimAsync(LateOfferRevision? revision) => EnrollmentDomainService.EnrollAsync(session,
            EnrollmentId.Generate(), First, null, DeliveryChoice.Onsite, new ParticipantVerifications(),
            new EnrollmentQuestions(), now.AddMinutes(2), offerId: offer, reviewedOffer: revision);

        (await ClaimAsync(null)).ShouldContainError(EnrollmentErrorCodes.OfferChanged);
        (await ClaimAsync(previous)).ShouldContainError(EnrollmentErrorCodes.OfferChanged);
        session.LateApprovals.Single().AcceptedAt.Should().BeNull();
        session.WaitingEntries.Should().Contain(entry => entry.Id == offer);
        session.Occurrences.Should().OnlyContain(item => item.Occupancy.Onsite == 1);
        session.DomainEvents.Should().BeEmpty();
        (await ClaimAsync(LateOfferRevision.For(session, session.LateApprovals.Single()))).ShouldBeSuccess();
        session.Occurrences.Should().OnlyContain(item => item.Occupancy.Onsite == 2);
    }
}
