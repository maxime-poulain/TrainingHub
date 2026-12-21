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
    public async Task ExpireOffers_AtOrAfterTwentyFourHours_NeverExtendsEnrollment(int delay)
    {
        var (session, participant, _) = await FullSessionAsync();
        var close = session.EnrollmentPeriod!.ClosesAt;
        var expires = close.AddHours(-6);
        EnrollmentDomainService.Withdraw(session, participant, close.AddHours(-30)).ShouldBeSuccess();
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
        session.WaitingEntries.Should().BeEmpty();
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
        next.ExpiresAt.Should().Be(Moments.Now.AddHours(24));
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
        next.ExpiresAt.Should().Be(Moments.Now.AddHours(24));
    }

    /// <summary>Undated classes pause every intake route and preserve a waiting member's priority.</summary>
    [Fact]
    public async Task Postponement_PausesOffersUntilTheLastDateReturns()
    {
        var (session, participant, calendar) = await FullSessionAsync();
        EnrollmentDomainService.Withdraw(session, participant, Moments.Now).ShouldBeSuccess();
        var original = session.WaitingEntries.Single(entry => entry.Member == First);
        var days = session.Occurrences.ToArray();
        session.ClearDomainEvents();
        foreach (var day in days)
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, Moments.Now).ShouldBeSuccess();
        }

        (await EnrollAsync(session, First, Moments.Now, original.Id)).ShouldContainError(ErrorCodes.NotFound);
        (await EnrollAsync(session, NewMember(), Moments.Now, remote: true)).ShouldContainError(TrainingSessionErrorCodes.DatesPending);
        (await EnrollmentDomainService.JoinWaitingListAsync(session, NewMember(), null,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldContainError(TrainingSessionErrorCodes.DatesPending);

        var now = Moments.Now.AddDays(2);
        session.ExpireOffers(now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, days[0].Id, Moments.ScheduleIn(37),
            RescheduleReason.Unforeseen, NewMember(), now).ShouldBeSuccess();
        session.WaitingEntries.Should().OnlyContain(entry => entry.ExpiresAt == null);
        session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().BeEmpty();

        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, days[1].Id, Moments.ScheduleIn(38),
            RescheduleReason.Unforeseen, NewMember(), now).ShouldBeSuccess();
        var renewed = session.WaitingEntries.Single(entry => entry.Member == First);
        renewed.Position.Should().Be(original.Position);
        renewed.Id.Should().NotBe(original.Id);
        renewed.ExpiresAt.Should().Be(now.AddHours(24));
        session.DomainEvents.OfType<SeatOfferedDomainEvent>().Should().ContainSingle().Which.Member.Should().Be(First);
        (await EnrollAsync(session, First, now, original.Id)).ShouldContainError(ErrorCodes.NotFound);
        (await EnrollAsync(session, First, now, renewed.Id)).ShouldBeSuccess();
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
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), Sessions.Title, member, null,
            remote ? DeliveryChoice.Remote : DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), now, offerId: id);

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
}
